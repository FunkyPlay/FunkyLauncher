// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace FunkyLauncher.Views;

/// <summary>
/// Questions and notices in the launcher's own dark style (instead of the white Windows MessageBox, which looked
/// out of place in videos and screenshots). Same arguments and result as MessageBox.Show.
/// </summary>
public static class Dialog
{
    public static MessageBoxResult Show(Window? owner, string text, string title,
        MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None, string? yesText = null, string? noText = null, bool danger = false, UIElement? extra = null)
    {
        var app = Application.Current;
        Brush Res(string key, Brush fallback) => app?.TryFindResource(key) as Brush ?? fallback;
        var result = buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel ? MessageBoxResult.No
                   : buttons == MessageBoxButton.OKCancel ? MessageBoxResult.Cancel : MessageBoxResult.OK;

        // iOS style: a glass sheet — width 560, radius 23, no Windows frame; the launcher behind it is
        // dimmed and blurred
        var win = new Window
        {
            Title = title, Owner = owner is { IsLoaded: true } ? owner : null,
            WindowStartupLocation = owner is { IsLoaded: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.Height, Width = 560, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = owner == null,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Foreground = Res("Text", Brushes.White),
        };
        if (app?.TryFindResource("UiFont") is FontFamily font) win.FontFamily = font;
        var dim = Dim(win.Owner);
        win.Content = Card(Body(text, title, buttons, icon, defaultResult, r => { result = r; win.Close(); }, yesText, noText, danger: danger, extra: extra), dim != null, dense: true);
        win.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
        win.MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) win.DragMove(); } catch { } };
        try { win.ShowDialog(); }
        finally { dim?.Invoke(); }
        return result;
    }

    /// <summary>The glass sheet: radius 23, 160° violet glass, a white 16 % edge with a top highlight, a soft shadow.
    /// overBlur: the launcher behind is dimmed and blurred, so the sheet may be see-through; otherwise it is a solid fill.
    /// dense: a notice or a question (mockup 9): the glass is denser than the subscribe sheet's (92 %).</summary>
    public static Border Card(UIElement body, bool overBlur = true, bool dense = false) => new()
    {
        CornerRadius = new CornerRadius(23), Background = ThemeColors.Res(!overBlur ? "SheetSolid" : dense ? "SheetFillDense" : "SheetFill"),
        BorderBrush = ThemeColors.Res("SheetEdge"), BorderThickness = new Thickness(1),
        Margin = new Thickness(24), Child = body,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 53, ShadowDepth = 13, Direction = 270, Opacity = 0.45 },
    };

    /// <summary>Dims (38 %) and blurs the owner window while a popup is open; returns how to undo it (null = nothing dimmed).</summary>
    public static Action? Dim(Window? owner)
    {
        if (owner?.Content is not Panel p) return null;
        var veil = new System.Windows.Shapes.Rectangle { Fill = ThemeColors.Res("DialogVeil"), IsHitTestVisible = false };
        Grid.SetColumnSpan(veil, 99); Grid.SetRowSpan(veil, 99); Panel.SetZIndex(veil, 999);
        p.Children.Add(veil);
        // the blur is one GPU effect on the window's content, only while the popup is open; a popup over a popup keeps the first blur
        var before = p.Effect;
        if (before == null) p.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 12, KernelType = System.Windows.Media.Effects.KernelType.Gaussian, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };
        return () => { p.Children.Remove(veil); if (before == null) p.Effect = null; };
    }

    /// <summary>For --shots: the dialog's content in a dark frame of the dialog's width, not shown on screen.</summary>
    internal static Border ForShots(string text, string title, MessageBoxButton buttons, MessageBoxImage icon, MessageBoxResult defaultResult = MessageBoxResult.None,
        string? yesText = null, string? noText = null, string? mark = null, bool danger = false, UIElement? extra = null)
    {
        var app = Application.Current;
        var b = new Border
        {
            Width = 608, Background = app?.TryFindResource("Bg") as Brush ?? Brushes.Black,
            Child = Card(Body(text, title, buttons, icon, defaultResult, _ => { }, yesText, noText, mark, danger, extra), dense: true),
        };
        if (app?.TryFindResource("UiFont") is FontFamily font) TextElement.SetFontFamily(b, font);
        TextElement.SetForeground(b, app?.TryFindResource("Text") as Brush ?? Brushes.White);
        return b;
    }

    private static StackPanel Body(string text, string title, MessageBoxButton buttons, MessageBoxImage icon,
        MessageBoxResult defaultResult, Action<MessageBoxResult> done, string? yesText = null, string? noText = null, string? mark = null, bool danger = false, UIElement? extra = null)
    {
        var app = Application.Current;
        Brush Res(string key, Brush fallback) => app?.TryFindResource(key) as Brush ?? fallback;

        // mark: a sign of its own instead of the icon's (the report window: a tick, it is good news, mockup 9)
        mark ??= icon switch
        {
            MessageBoxImage.Warning => "!",
            MessageBoxImage.Error => "×",
            MessageBoxImage.Question => "?",
            MessageBoxImage.Information => "i",
            _ => "",
        };
        // iOS style (mockup 9): a rounded square icon (43, radius 13) above the title, the title (21/600), the text (13/300),
        // the buttons on the right: the grey ones first, the main one last
        var root = new StackPanel { Margin = new Thickness(29, 27, 29, 23) };
        if (mark.Length > 0)
            root.Children.Add(new Border
            {
                Width = 43, Height = 43, CornerRadius = new CornerRadius(13), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 15),
                // an error is red only in its icon and its title; the buttons stay as everywhere
                Background = icon == MessageBoxImage.Error
                    ? new LinearGradientBrush(Color.FromRgb(0xFF, 0x5A, 0x6E), Color.FromRgb(0xE0, 0x2F, 0x4A), 45)
                    : icon is MessageBoxImage.Warning
                    ? new LinearGradientBrush(ThemeColors.ResColor("DialogMarkWarn0"), ThemeColors.ResColor("DialogMarkWarn1"), 45)
                    : new LinearGradientBrush(ThemeColors.ResColor("DialogMark0"), ThemeColors.ResColor("DialogMark1"), 45),
                Child = mark == "✓" && app?.TryFindResource("IcoToolPc") is Geometry tick
                    // the font draws "✓" like a root sign; the same line tick as the "Can my PC run it?" tool card
                    ? new Viewbox
                    {
                        Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        Child = new Canvas
                        {
                            Width = 24, Height = 24,
                            Children =
                            {
                                new System.Windows.Shapes.Path
                                {
                                    Data = tick, Stroke = ThemeColors.Res("DialogMarkText"), StrokeThickness = 2.2,
                                    StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                                },
                            },
                        },
                    }
                    : new TextBlock { Text = mark, FontWeight = FontWeights.SemiBold, FontSize = 20, Foreground = ThemeColors.Res("DialogMarkText"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        root.Children.Add(new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = icon == MessageBoxImage.Error ? new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x7D)) : Res("Text", Brushes.White), FontFamily = app?.TryFindResource("TitleFont") as FontFamily ?? new FontFamily("Segoe UI"), TextWrapping = TextWrapping.Wrap });
        root.Children.Add(new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeights.Light, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Foreground = Res("Text2", Brushes.White), Margin = new Thickness(0, 8, 0, 0) });
        if (extra != null) root.Children.Add(extra); // e.g. the expansion's mods to tick

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var added = new List<(Button B, bool Primary)>();
        void Add(string label, MessageBoxResult r, bool primary)
        {
            var b = new Button { Content = label, MinWidth = 110, Height = 39, Margin = new Thickness(9, 0, 0, 0), Padding = new Thickness(22, 0, 22, 0), FontSize = 13.5 };
            if (app?.TryFindResource(primary ? "MainButton" : "SecondaryButton") is Style st) b.Style = st;
            Glass.SetRadius(b, 12); // the sheet's buttons: radius 12 (mockup 1)
            b.Click += (_, _) => done(r);
            if (primary) b.IsDefault = true;
            added.Add((b, primary));
        }
        var ru = Core.Loc.Lang != "en";
        if (danger && buttons == MessageBoxButton.YesNo)
        {
            // (mockup "Delete the mod"): "Cancel" grey on the left, the red "Delete" on the right; Enter does not delete
            Add(noText ?? Core.Loc.T("dialog.no"), MessageBoxResult.No, false);
            Add(yesText ?? Core.Loc.T("dialog.yes"), MessageBoxResult.Yes, false);
            var del = added[^1].B;
            del.Background = new SolidColorBrush(Color.FromRgb(0xE0, 0x55, 0x6A));
            del.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0x55, 0x6A));
            del.Foreground = Brushes.White;
            foreach (var (b, _) in added) row.Children.Add(b);
            root.Children.Add(row);
            return root;
        }
        switch (buttons)
        {
            case MessageBoxButton.YesNo:
            case MessageBoxButton.YesNoCancel:
                var yesFirst = defaultResult != MessageBoxResult.No;
                Add(yesText ?? (ru ? "Да" : "Yes"), MessageBoxResult.Yes, yesFirst);
                Add(noText ?? (ru ? "Нет" : "No"), MessageBoxResult.No, !yesFirst);
                if (buttons == MessageBoxButton.YesNoCancel) Add(ru ? "Отмена" : "Cancel", MessageBoxResult.Cancel, false);
                break;
            case MessageBoxButton.OKCancel:
                Add("OK", MessageBoxResult.OK, defaultResult != MessageBoxResult.Cancel);
                Add(ru ? "Отмена" : "Cancel", MessageBoxResult.Cancel, defaultResult == MessageBoxResult.Cancel);
                break;
            default:
                Add("OK", MessageBoxResult.OK, true);
                break;
        }
        foreach (var (b, _) in added.OrderBy(x => x.Primary)) row.Children.Add(b); // the main (pink) button on the right
        root.Children.Add(row);
        return root;
    }
}
