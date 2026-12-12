using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FunkyLauncher.Views;

/// <summary>Design 11.12: a modlist without our own frame (no official game art, Legal) gets the theme's backdrop gradient,
/// and a "soon" one the word "Coming soon" in the middle; no game pictures.</summary>
internal static class NoPicture
{
    // Design 11.12: not a black hole: a soft spot of the theme colour on the window colour, like the Home backdrop
    public static Brush Fill()
    {
        var bg = Application.Current.TryFindResource("BgColor") is Color c ? c : ThemeColors.ResColor("NoPicture1");
        var b = new RadialGradientBrush { GradientOrigin = new Point(0.72, 0.28), Center = new Point(0.72, 0.28), RadiusX = 0.75, RadiusY = 1.1 };
        b.GradientStops.Add(new GradientStop(ThemeColors.WithAlpha(ThemeColors.Pink, 0x70), 0));
        b.GradientStops.Add(new GradientStop(ThemeColors.WithAlpha(ThemeColors.Pink, 0x22), 0.5));
        b.GradientStops.Add(new GradientStop(bg, 1));
        return b;
    }

    public static TextBlock SoonLabel()
    {
        var t = new TextBlock { Text = Services.Build.Ui.T("Скоро", "Coming soon"), FontSize = 22, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        t.SetResourceReference(TextBlock.FontFamilyProperty, "TitleFont");
        return t;
    }
}
