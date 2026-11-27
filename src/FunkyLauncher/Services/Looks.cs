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
    // accent (Pink, PinkSoft, Cyan) and the theme's own background (Bg, Panel, Card, CardActive), used with "Theme background".
    // "Neon" is the launcher's own look (nothing is overridden).
    public static readonly Dictionary<string, (string Name, string En, string Pink, string PinkSoft, string Cyan, string Bg, string Panel, string Card, string CardActive)> Accents = new()
    {
        ["neon"] = ("Неон", "Neon", "#FF3FD2", "#3A1233", "#7AE8FF", "", "", "", ""),
        ["ocean"] = ("Океан", "Ocean", "#3C9DFF", "#10294A", "#5FF0D0", "#060A12", "#0B111C", "#101A2A", "#16263E"),
        ["sunset"] = ("Закат", "Sunset", "#FF8A3C", "#40210E", "#FFD166", "#0D0807", "#140D0B", "#1D1310", "#2B1B15"),
        ["ruby"] = ("Рубин", "Ruby", "#FF3B5C", "#3F0F1A", "#FFC857", "#0C0709", "#130B0E", "#1C1014", "#2A161D"),
        ["cosmos"] = ("Космос", "Cosmos", "#8B7BFF", "#221C4A", "#7AE8FF", "#08081A", "#0D0D24", "#141432", "#1E1E4A"),
        ["wasteland"] = ("Пустошь", "Wasteland", "#E8C547", "#3A300F", "#7CE38B", "#0A0A07", "#11110C", "#191912", "#26261A"),
    };

    public static readonly Dictionary<string, (string Name, string En, string Bg, string Panel, string Card, string CardActive)> Bases = new()
    {
        ["dark"] = ("Фон темы", "Theme background", "", "", "", ""),
        ["oled"] = ("Чёрный (OLED)", "Black (OLED)", "#000000", "#08080B", "#101015", "#1A1A22"),
        ["violet"] = ("Фиолетовый", "Violet", "#120C1A", "#1A1224", "#22182E", "#2C2040"),
    };

    private static readonly Dictionary<string, Color> Original = new();
    private static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;

    private static void SetBrush(string key, string hex)
    {
        if (Application.Current?.Resources[key] is not SolidColorBrush b) return;
        if (!Original.ContainsKey(key)) Original[key] = b.Color;
        var c = hex.Length > 0 ? (Color)ColorConverter.ConvertFromString(hex) : Original[key];
        Application.Current.Resources[key] = new SolidColorBrush(c); // pages that take the colour dynamically change at once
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
            var b = s.ThemeBase is "dark" or "" || !Bases.TryGetValue(s.ThemeBase, out var y) ? (a.Bg, a.Panel, a.Card, a.CardActive) : (y.Bg, y.Panel, y.Card, y.CardActive);
            SetBrush("Bg", b.Item1); SetBrush("Panel", b.Item2); SetBrush("Card", b.Item3); SetBrush("CardActive", b.Item4);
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

        root.Children.Add(Head(T("Цвет", "Colour")));
        var acc = new WrapPanel();
        foreach (var (id, a) in Accents)
        {
            var b = Btn((s.ThemeAccent == id ? "✓ " : "") + T(a.Name, a.En), s.ThemeAccent == id, () => Set(() => s.ThemeAccent = id));
            b.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(a.Pink)); b.BorderThickness = new Thickness(2);
            acc.Children.Add(b);
        }
        root.Children.Add(acc);
        root.Children.Add(Head(T("Фон", "Background")));
        var bas = new WrapPanel();
        foreach (var (id, b) in Bases)
            bas.Children.Add(Btn((s.ThemeBase == id ? "✓ " : "") + T(b.Name, b.En), s.ThemeBase == id, () => Set(() => s.ThemeBase = id)));
        root.Children.Add(bas);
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
