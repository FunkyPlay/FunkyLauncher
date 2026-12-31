// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// the QR codes for supporting the project, on the "About" page only. Russian: CloudTips, Boosty,
/// Ko-fi and PayPal, English: Ko-fi and PayPal. A code is a picture inside the launcher, a button only opens the browser: the launcher sends nothing.
/// Never next to a game, a modlist or an install, and not in the Nexus version.
/// </summary>
internal static class SupportCodes
{
    internal sealed record Code(string Name, string Url, string Picture);

    internal static Code[] For(string lang)
    {
        var kofi = new Code("Ko-fi", "https://ko-fi.com/funkyplay", "qr-kofi.png");
        var paypal = new Code("PayPal", "https://paypal.me/FunkyPlay", "qr-paypal.png");
        if (lang == "en") return new[] { kofi, paypal };
        // ".../donate" is the address the phone opens in the browser, at the donation itself, not in Boosty's app
        return new[] { new Code("CloudTips", "https://pay.cloudtips.ru/p/0d4946ba", "qr-cloudtips.png"), new Code("Boosty", "https://boosty.to/by.funky/donate", "qr-boosty.png"), kofi, paypal };
    }

    private static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;
    private static object R(string key) => Application.Current.FindResource(key);

    internal static string Title => T("Помоги проекту", "Support the project");
    internal static string Lead => T("Добровольно. Ничего не покупается, доступа и бонусов не даёт. Лаунчер бесплатный для всех.",
        "Voluntary. You are not buying anything: no access, no bonuses. The launcher is free for everyone.");
    internal static string How => T("Наведи камеру телефона на код или нажми кнопку под ним.", "Point your phone camera at a code or press the button under it.");
    internal static string Service => T("Деньги принимает сервис, действуют его условия.", "The service takes the payment, and its terms apply.");

    /// <summary>The codes side by side: the picture as it is (29 or 33 cells and its white edge), a button and the address.</summary>
    internal static StackPanel Row()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in For(Loc.Lang))
        {
            var img = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/" + c.Picture)), Width = 148, Height = 148 };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            System.Windows.Automation.AutomationProperties.SetName(img, T("QR-код: ", "QR code: ") + c.Name);
            var go = new Button { Content = c.Name + " ↗", Style = (Style)R("SecondaryButton"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 12, 0, 0) };
            var url = c.Url;
            go.Click += (_, _) => PlayService.OpenUrl(url);
            row.Children.Add(new StackPanel
            {
                Margin = new Thickness(row.Children.Count == 0 ? 0 : 28, 0, 0, 0),
                Children =
                {
                    new Border { Background = Brushes.White, CornerRadius = new CornerRadius(14), Padding = new Thickness(4), Child = img },
                    go,
                    new TextBlock { Text = c.Url["https://".Length..], Style = (Style)R("BodyText"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) },
                },
            });
        }
        return row;
    }

    internal static StackPanel Words()
    {
        var p = new StackPanel();
        p.Children.Add(new TextBlock { Text = Title, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        p.Children.Add(new TextBlock { Text = Lead, Style = (Style)R("BodyText"), LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        p.Children.Add(new TextBlock { Text = How, Style = (Style)R("BodyText"), LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        p.Children.Add(new TextBlock { Text = Service, Style = (Style)R("BodyText"), LineHeight = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        return p;
    }
}
