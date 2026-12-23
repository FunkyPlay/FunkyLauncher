// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Views;

/// <summary>the pictures of the two Cyberpunk modlists, in one place (they were picked by the game in three): frames of the
/// modlists themselves instead of the catalog's banner.jpg. The frame is whole on every size: the narrow Home tile and the wide header
/// have pictures of their own, drawn by one side over the picture's colour.</summary>
internal static class Covers
{
    private static bool Own(string? banner) => banner == "res:/Assets/banner.jpg";
    private static string Name(Modlist m) => m.Id == "neon-nights-251" ? "runner-nights" : "neon-nights";

    private static Color Back(Modlist m) => m.Id == "neon-nights-251" ? Color.FromRgb(0x0a, 0x0f, 0x0c) : Color.FromRgb(0x06, 0x0a, 0x20);

    /// <summary>The narrow tile of the Home page, 1080x1602.</summary>
    public static string? Home(Modlist m, string? banner) => Own(banner) ? $"res:/Assets/home-{Name(m)}.jpg" : banner;

    /// <summary>Paints <paramref name="host"/>: our own covers by the width from the top (the Home tile) or by the height from the
    /// right edge (the header), the rest in the picture's colour; any other picture fills the place as before.</summary>
    public static void Paint(Border host, Modlist m, string? banner, ImageSource? img, bool header)
    {
        if (host.Tag is SizeChangedEventHandler old) { host.SizeChanged -= old; host.Tag = null; }
        if (img == null) { host.Background = NoPicture.Fill(); return; }
        host.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        if (!Own(banner)) return;
        void Draw(double w, double h)
        {
            if (w < 1 || h < 1) return;
            var all = new Rect(0, 0, w, h);
            var k = img.Width / img.Height;
            var g = new DrawingGroup { ClipGeometry = new RectangleGeometry(all) };
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Back(m)), null, new RectangleGeometry(all)));
            g.Children.Add(new ImageDrawing(img, header ? new Rect(w - h * k, 0, h * k, h) : new Rect(0, 0, w, w / k)));
            host.Background = new DrawingBrush(g) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all };
        }
        SizeChangedEventHandler on = (_, e) => Draw(e.NewSize.Width, e.NewSize.Height);
        host.Tag = on; host.SizeChanged += on;
        Draw(host.ActualWidth, host.ActualHeight);
    }

    /// <summary>Width / height of our own header frame (it is drawn by the height, pressed to the right edge); null for other pictures.</summary>
    public static double? HeaderAspect(string? banner, ImageSource? img) => Own(banner) && img is { Height: > 0 } ? img.Width / img.Height : null;

    /// <summary>The cover of the Library tiles.</summary>
    public static string? Tile(Modlist m, string? banner) => Own(banner) ? $"res:/Assets/tile-{Name(m)}.jpg" : banner;

    /// <summary>The wide picture on top of the modlist's page, 2560x640.</summary>
    public static string? Header(Modlist m, string? banner) => Own(banner) ? $"res:/Assets/header-{Name(m)}.jpg" : banner;
}
