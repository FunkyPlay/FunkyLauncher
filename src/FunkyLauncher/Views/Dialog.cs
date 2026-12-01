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
        MessageBoxResult defaultResult = MessageBoxResult.None, string? yesText = null, string? noText = null)
    {
        var app = Application.Current;
        Brush Res(string key, Brush fallback) => app?.TryFindResource(key) as Brush ?? fallback;
        var result = buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel ? MessageBoxResult.No
                   : buttons == MessageBoxButton.OKCancel ? MessageBoxResult.Cancel : MessageBoxResult.OK;

        // style v5 (Design 01.12): a card of its own — width 560, radius 28, #1B1B22, no Windows frame; the launcher behind it is dimmed 55%
        var win = new Window
        {
            Title = title, Owner = owner is { IsLoaded: true } ? owner : null,
            WindowStartupLocation = owner is { IsLoaded: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.Height, Width = 560, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = owner == null,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Foreground = Res("Text", Brushes.White),
        };
        if (app?.TryFindResource("UiFont") is FontFamily font) win.FontFamily = font;
        win.Content = Card(Body(text, title, buttons, icon, defaultResult, r => { result = r; win.Close(); }, yesText, noText));
        win.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
        win.MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) win.DragMove(); } catch { } };
        var dim = Dim(win.Owner);
        try { win.ShowDialog(); }
        finally { dim?.Invoke(); }
        return result;
    }

    /// <summary>The dialog card: #1B1B22, radius 28, a 1 px line, a soft shadow.</summary>
    public static Border Card(UIElement body) => new()
    {
        CornerRadius = new CornerRadius(28), Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x22)),
        BorderBrush = Application.Current?.TryFindResource("Line") as Brush ?? Brushes.DimGray, BorderThickness = new Thickness(1),
        Margin = new Thickness(24), Child = body,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 40, ShadowDepth = 12, Direction = 270, Opacity = 0.55 },
    };

    /// <summary>Dims the owner window 55% while a dialog is open; returns how to undo it (null = nothing dimmed).</summary>
    public static Action? Dim(Window? owner)
    {
        if (owner?.Content is not Panel p) return null;
        var veil = new System.Windows.Shapes.Rectangle { Fill = new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)), IsHitTestVisible = false };
        Grid.SetColumnSpan(veil, 99); Grid.SetRowSpan(veil, 99); Panel.SetZIndex(veil, 999);
        p.Children.Add(veil);
        return () => p.Children.Remove(veil);
    }

    /// <summary>For --shots: the dialog's content in a dark frame of the dialog's width, not shown on screen.</summary>
    internal static Border ForShots(string text, string title, MessageBoxButton buttons, MessageBoxImage icon, MessageBoxResult defaultResult = MessageBoxResult.None,
        string? yesText = null, string? noText = null)
    {
        var app = Application.Current;
        var b = new Border
        {
            Width = 608, Background = app?.TryFindResource("Bg") as Brush ?? Brushes.Black,
            Child = Card(Body(text, title, buttons, icon, defaultResult, _ => { }, yesText, noText)),
        };
        if (app?.TryFindResource("UiFont") is FontFamily font) TextElement.SetFontFamily(b, font);
        TextElement.SetForeground(b, app?.TryFindResource("Text") as Brush ?? Brushes.White);
        return b;
    }

    private static StackPanel Body(string text, string title, MessageBoxButton buttons, MessageBoxImage icon,
        MessageBoxResult defaultResult, Action<MessageBoxResult> done, string? yesText = null, string? noText = null)
    {
        var app = Application.Current;
        Brush Res(string key, Brush fallback) => app?.TryFindResource(key) as Brush ?? fallback;

        var mark = icon switch
        {
            MessageBoxImage.Warning => "!",
            MessageBoxImage.Error => "×",
            MessageBoxImage.Question => "?",
            MessageBoxImage.Information => "i",
            _ => "",
        };
        // style v5: a round icon above the title, the title, the text, the buttons on the right — the grey ones first, the pink main one last
        var root = new StackPanel { Margin = new Thickness(30, 28, 30, 26) };
        if (mark.Length > 0)
            root.Children.Add(new Border
            {
                Width = 46, Height = 46, CornerRadius = new CornerRadius(23), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 16),
                Background = icon is MessageBoxImage.Warning or MessageBoxImage.Error
                    ? new LinearGradientBrush(Color.FromArgb(0xCC, 0xFF, 0x3F, 0xD2), Color.FromArgb(0x88, 0xFF, 0x3F, 0xD2), 45)
                    : new LinearGradientBrush(Color.FromArgb(0x66, 0xFF, 0x3F, 0xD2), Color.FromArgb(0x44, 0x7A, 0xE8, 0xFF), 45),
                Child = new TextBlock { Text = mark, FontWeight = FontWeights.Bold, FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        root.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.Bold, FontFamily = app?.TryFindResource("TitleFont") as FontFamily ?? new FontFamily("Segoe UI"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        root.Children.Add(new TextBlock { Text = text, FontSize = 14.5, LineHeight = 22, TextWrapping = TextWrapping.Wrap, Foreground = Res("Text2", Brushes.White) });

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        var added = new List<(Button B, bool Primary)>();
        void Add(string label, MessageBoxResult r, bool primary)
        {
            var b = new Button { Content = label, MinWidth = 90, Height = 44, Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(22, 0, 22, 0), FontSize = 14.5 };
            if (app?.TryFindResource(primary ? "MainButton" : "SecondaryButton") is Style st) b.Style = st;
            b.Click += (_, _) => done(r);
            if (primary) b.IsDefault = true;
            added.Add((b, primary));
        }
        var ru = Core.Loc.Lang != "en";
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
