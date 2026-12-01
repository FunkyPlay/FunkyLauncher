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

    // backgrounds: "" = the app's own v5 colours; OLED has no colour spots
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
            // the window's soft spots take the theme's pair of accents (20% / 13%); OLED has none
            var oled = s.ThemeBase == "oled";
            Spot("SpotA", oled ? null : (Color)ColorConverter.ConvertFromString(a.Pink), 0x33);
            Spot("SpotB", oled ? null : (Color)ColorConverter.ConvertFromString(a.Cyan), 0x21);
        }
        catch (Exception ex) { AppLog.Write("theme: " + ex.Message); }
    }

    /// <summary>The panel in Settings → Look. changed: after any change (the window repaints its pages).</summary>
    public static void Fill(StackPanel root, Settings s, Action<string?> setHomeBg, Action changed)
    {
        root.Children.Clear();
        Style? St(bool primary) => Application.Current?.TryFindResource(primary ? "PrimaryButton" : "SecondaryButton") as Style;
        Button Btn(string text, bool primary, Action click)
        {
            var b = new Button { Content = text, Height = 32, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 8), FontSize = 13, Style = St(primary) };
            b.Click += (_, _) => click();
            return b;
        }
        TextBlock Head(string text) => new() { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        TextBlock Note(string text, double top = 0) => new() { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0), Foreground = Application.Current?.TryFindResource("Muted") as Brush };
        void Set(Action a) { a(); s.Save(); Apply(s); changed(); Fill(root, s, setHomeBg, changed); }

        // style v5 (Design 01.12, launcher_settings): the theme as colour tiles (accent → second colour), the background as a segment
        var themeRow = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var tiles = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, a) in Accents)
        {
            var on = s.ThemeAccent == id;
            var tile = new Border
            {
                Width = 52, Height = 38, CornerRadius = new CornerRadius(12), Margin = new Thickness(8, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand,
                Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a.Pink), (Color)ColorConverter.ConvertFromString(a.Cyan), 0),
                BorderBrush = on ? Brushes.White : Brushes.Transparent, BorderThickness = new Thickness(2.5), ToolTip = T(a.Name, a.En),
            };
            var tid = id;
            tile.MouseLeftButtonUp += (_, _) => Set(() => s.ThemeAccent = tid);
            tiles.Children.Add(tile);
        }
        DockPanel.SetDock(tiles, Dock.Right);
        themeRow.Children.Add(tiles);
        themeRow.Children.Add(new TextBlock { Text = T("Тема", "Theme") + " · " + T(Accents.TryGetValue(s.ThemeAccent, out var cur) ? cur.Name : "Неон", Accents.TryGetValue(s.ThemeAccent, out var cur2) ? cur2.En : "Neon"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(themeRow);
        var baseRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, b) in Bases)
        {
            var bid = id;
            var btn = new Button { Content = T(b.Name, b.En), Height = 32, Padding = new Thickness(14, 0, 14, 0), FontSize = 13,
                Style = Application.Current?.TryFindResource(s.ThemeBase == id ? "SegmentActive" : "SegmentButton") as Style };
            btn.Click += (_, _) => Set(() => s.ThemeBase = bid);
            seg.Children.Add(btn);
        }
        var segHost = new Border { Style = Application.Current?.TryFindResource("SegmentHost") as Style, Child = seg };
        DockPanel.SetDock(segHost, Dock.Right);
        baseRow.Children.Add(segHost);
        baseRow.Children.Add(new TextBlock { Text = T("Фон", "Background"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(baseRow);
        if (s.ThemeAccent != "neon" || s.ThemeBase != "dark")
            root.Children.Add(new WrapPanel { Children = { Btn(T("Вернуть стандартную тему", "Back to the standard theme"), false, () => Set(() => { s.ThemeAccent = "neon"; s.ThemeBase = "dark"; })) } });
        root.Children.Add(Note(T("Тема меняется сразу; если какая-то часть окна осталась старого цвета — она обновится после перезапуска лаунчера.",
            "The theme changes at once; if some part of the window keeps the old colour, it follows after a launcher restart.")));

        root.Children.Add(new Border { Height = 16 });
        root.Children.Add(Head(T("Обои на главной", "Home wallpaper")));
        root.Children.Add(Note(s.HomeBg.Length > 0 ? s.HomeBg : T("Сейчас — обои FunkyPlay.", "Now — the FunkyPlay wallpaper.")));
        var bg = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        bg.Children.Add(Btn(T("Картинка или видео…", "Picture or video…"), false, () =>
        {
            var dlg = new OpenFileDialog { Filter = T("Картинки и видео", "Pictures and videos") + "|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.mp4;*.wmv;*.mov" };
            if (dlg.ShowDialog() != true) return;
            s.HomeBg = dlg.FileName; s.Save(); setHomeBg(s.HomeBg); Fill(root, s, setHomeBg, changed);
        }));
        if (s.HomeBg.Length > 0)
            bg.Children.Add(Btn(T("Вернуть обои FunkyPlay", "Back to the FunkyPlay wallpaper"), false, () => { s.HomeBg = ""; s.Save(); setHomeBg(null); Fill(root, s, setHomeBg, changed); }));
        root.Children.Add(bg);
        root.Children.Add(Note(T("Видео играет без звука по кругу. Файл берётся с твоего ПК и никуда не отправляется.", "A video plays muted in a loop. The file stays on your PC and is sent nowhere.")));
    }
}
