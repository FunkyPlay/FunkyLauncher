// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// Generated from Design's "значки площадок" (official marks, simple-icons; Funky "да, скачивай" 01.12). Do not redraw or recolour.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>The platforms' marks (24×24 paths in their own colours) and the "Follow" row of round icons (Funky 01.12, 19+26).</summary>
public static class BrandIcons
{
    private static readonly Dictionary<string, (string Path, string Fill)[]> Marks = new()
    {
        // Discord: the official symbol from discord.com/branding ("Symbol", white; Design's discord.svg 11.12), the path as is in its own
        // 126.644×96 box (fitted into 24×24 by MarkBoxes, the shape unchanged). Legal 11.12: official only, white or #5865F2, never the theme colour.
        ["discord"] = new[] { ("M81.15,0c-1.2376,2.1973-2.3489,4.4704-3.3591,6.794-9.5975-1.4396-19.3718-1.4396-28.9945,0-.985-2.3236-2.1216-4.5967-3.3591-6.794-9.0166,1.5407-17.8059,4.2431-26.1405,8.0568C2.779,32.5304-1.6914,56.3725.5312,79.8863c9.6732,7.1476,20.5083,12.603,32.0505,16.0884,2.6014-3.4854,4.8998-7.1981,6.8698-11.0623-3.738-1.3891-7.3497-3.1318-10.8098-5.1523.9092-.6567,1.7932-1.3386,2.6519-1.9953,20.281,9.547,43.7696,9.547,64.0758,0,.8587.7072,1.7427,1.3891,2.6519,1.9953-3.4601,2.0457-7.0718,3.7632-10.835,5.1776,1.97,3.8642,4.2683,7.5769,6.8698,11.0623,11.5419-3.4854,22.3769-8.9156,32.0509-16.0631,2.626-27.2771-4.496-50.9172-18.817-71.8548C98.9811,4.2684,90.1918,1.5659,81.1752.0505l-.0252-.0505ZM42.2802,65.4144c-6.2383,0-11.4159-5.6575-11.4159-12.6535s4.9755-12.6788,11.3907-12.6788,11.5169,5.708,11.4159,12.6788c-.101,6.9708-5.026,12.6535-11.3907,12.6535ZM84.3576,65.4144c-6.2637,0-11.3907-5.6575-11.3907-12.6535s4.9755-12.6788,11.3907-12.6788,11.4917,5.708,11.3906,12.6788c-.101,6.9708-5.026,12.6535-11.3906,12.6535Z", "#FFFFFF") },
        ["facebook"] = new[] { ("M9.101 23.691v-7.98H6.627v-3.667h2.474v-1.58c0-4.085 1.848-5.978 5.858-5.978.401 0 .955.042 1.468.103a8.68 8.68 0 0 1 1.141.195v3.325a8.623 8.623 0 0 0-.653-.036 26.805 26.805 0 0 0-.733-.009c-.707 0-1.259.096-1.675.309a1.686 1.686 0 0 0-.679.622c-.258.42-.374.995-.374 1.752v1.297h3.919l-.386 2.103-.287 1.564h-3.246v8.245C19.396 23.238 24 18.179 24 12.044c0-6.627-5.373-12-12-12s-12 5.373-12 12c0 5.628 3.874 10.35 9.101 11.647Z", "#0866FF") },
        ["github"] = new[] { ("M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12", "#FFFFFF") },
        ["instagram"] = new[] { ("M7.0301.084c-1.2768.0602-2.1487.264-2.911.5634-.7888.3075-1.4575.72-2.1228 1.3877-.6652.6677-1.075 1.3368-1.3802 2.127-.2954.7638-.4956 1.6365-.552 2.914-.0564 1.2775-.0689 1.6882-.0626 4.947.0062 3.2586.0206 3.6671.0825 4.9473.061 1.2765.264 2.1482.5635 2.9107.308.7889.72 1.4573 1.388 2.1228.6679.6655 1.3365 1.0743 2.1285 1.38.7632.295 1.6361.4961 2.9134.552 1.2773.056 1.6884.069 4.9462.0627 3.2578-.0062 3.668-.0207 4.9478-.0814 1.28-.0607 2.147-.2652 2.9098-.5633.7889-.3086 1.4578-.72 2.1228-1.3881.665-.6682 1.0745-1.3378 1.3795-2.1284.2957-.7632.4966-1.636.552-2.9124.056-1.2809.0692-1.6898.063-4.948-.0063-3.2583-.021-3.6668-.0817-4.9465-.0607-1.2797-.264-2.1487-.5633-2.9117-.3084-.7889-.72-1.4568-1.3876-2.1228C21.2982 1.33 20.628.9208 19.8378.6165 19.074.321 18.2017.1197 16.9244.0645 15.6471.0093 15.236-.005 11.977.0014 8.718.0076 8.31.0215 7.0301.0839m.1402 21.6932c-1.17-.0509-1.8053-.2453-2.2287-.408-.5606-.216-.96-.4771-1.3819-.895-.422-.4178-.6811-.8186-.9-1.378-.1644-.4234-.3624-1.058-.4171-2.228-.0595-1.2645-.072-1.6442-.079-4.848-.007-3.2037.0053-3.583.0607-4.848.05-1.169.2456-1.805.408-2.2282.216-.5613.4762-.96.895-1.3816.4188-.4217.8184-.6814 1.3783-.9003.423-.1651 1.0575-.3614 2.227-.4171 1.2655-.06 1.6447-.072 4.848-.079 3.2033-.007 3.5835.005 4.8495.0608 1.169.0508 1.8053.2445 2.228.408.5608.216.96.4754 1.3816.895.4217.4194.6816.8176.9005 1.3787.1653.4217.3617 1.056.4169 2.2263.0602 1.2655.0739 1.645.0796 4.848.0058 3.203-.0055 3.5834-.061 4.848-.051 1.17-.245 1.8055-.408 2.2294-.216.5604-.4763.96-.8954 1.3814-.419.4215-.8181.6811-1.3783.9-.4224.1649-1.0577.3617-2.2262.4174-1.2656.0595-1.6448.072-4.8493.079-3.2045.007-3.5825-.006-4.848-.0608M16.953 5.5864A1.44 1.44 0 1 0 18.39 4.144a1.44 1.44 0 0 0-1.437 1.4424M5.8385 12.012c.0067 3.4032 2.7706 6.1557 6.173 6.1493 3.4026-.0065 6.157-2.7701 6.1506-6.1733-.0065-3.4032-2.771-6.1565-6.174-6.1498-3.403.0067-6.156 2.771-6.1496 6.1738M8 12.0077a4 4 0 1 1 4.008 3.9921A3.9996 3.9996 0 0 1 8 12.0077", "#FFFFFF") },
        ["telegram"] = new[] { ("M11.944 0A12 12 0 0 0 0 12a12 12 0 0 0 12 12 12 12 0 0 0 12-12A12 12 0 0 0 12 0a12 12 0 0 0-.056 0zm4.962 7.224c.1-.002.321.023.465.14a.506.506 0 0 1 .171.325c.016.093.036.306.02.472-.18 1.898-.962 6.502-1.36 8.627-.168.9-.499 1.201-.82 1.23-.696.065-1.225-.46-1.9-.902-1.056-.693-1.653-1.124-2.678-1.8-1.185-.78-.417-1.21.258-1.91.177-.184 3.247-2.977 3.307-3.23.007-.032.014-.15-.056-.212s-.174-.041-.249-.024c-.106.024-1.793 1.14-5.061 3.345-.48.33-.913.49-1.302.48-.428-.008-1.252-.241-1.865-.44-.752-.245-1.349-.374-1.297-.789.027-.216.325-.437.893-.663 3.498-1.524 5.83-2.529 6.998-3.014 3.332-1.386 4.025-1.627 4.476-1.635z", "#26A5E4") },
        ["tiktok"] = new[] { ("M12.525.02c1.31-.02 2.61-.01 3.91-.02.08 1.53.63 3.09 1.75 4.17 1.12 1.11 2.7 1.62 4.24 1.79v4.03c-1.44-.05-2.89-.35-4.2-.97-.57-.26-1.1-.59-1.62-.93-.01 2.92.01 5.84-.02 8.75-.08 1.4-.54 2.79-1.35 3.94-1.31 1.92-3.58 3.17-5.91 3.21-1.43.08-2.86-.31-4.08-1.03-2.02-1.19-3.44-3.37-3.65-5.71-.02-.5-.03-1-.01-1.49.18-1.9 1.12-3.72 2.58-4.96 1.66-1.44 3.98-2.13 6.15-1.72.02 1.48-.04 2.96-.04 4.44-.99-.32-2.15-.23-3.02.37-.63.41-1.11 1.04-1.36 1.75-.21.51-.15 1.07-.14 1.61.24 1.64 1.82 3.02 3.5 2.87 1.12-.01 2.19-.66 2.77-1.61.19-.33.4-.67.41-1.06.1-1.79.06-3.57.07-5.36.01-4.03-.01-8.05.02-12.07z", "#FFFFFF") },
        ["vk"] = new[] { ("m9.489.004.729-.003h3.564l.73.003.914.01.433.007.418.011.403.014.388.016.374.021.36.025.345.03.333.033c1.74.196 2.933.616 3.833 1.516.9.9 1.32 2.092 1.516 3.833l.034.333.029.346.025.36.02.373.025.588.012.41.013.644.009.915.004.98-.001 3.313-.003.73-.01.914-.007.433-.011.418-.014.403-.016.388-.021.374-.025.36-.03.345-.033.333c-.196 1.74-.616 2.933-1.516 3.833-.9.9-2.092 1.32-3.833 1.516l-.333.034-.346.029-.36.025-.373.02-.588.025-.41.012-.644.013-.915.009-.98.004-3.313-.001-.73-.003-.914-.01-.433-.007-.418-.011-.403-.014-.388-.016-.374-.021-.36-.025-.345-.03-.333-.033c-1.74-.196-2.933-.616-3.833-1.516-.9-.9-1.32-2.092-1.516-3.833l-.034-.333-.029-.346-.025-.36-.02-.373-.025-.588-.012-.41-.013-.644-.009-.915-.004-.98.001-3.313.003-.73.01-.914.007-.433.011-.418.014-.403.016-.388.021-.374.025-.36.03-.345.033-.333c.196-1.74.616-2.933 1.516-3.833.9-.9 2.092-1.32 3.833-1.516l.333-.034.346-.029.36-.025.373-.02.588-.025.41-.012.644-.013.915-.009ZM6.79 7.3H4.05c.13 6.24 3.25 9.99 8.72 9.99h.31v-3.57c2.01.2 3.53 1.67 4.14 3.57h2.84c-.78-2.84-2.83-4.41-4.11-5.01 1.28-.74 3.08-2.54 3.51-4.98h-2.58c-.56 1.98-2.22 3.78-3.8 3.95V7.3H10.5v6.92c-1.6-.4-3.62-2.34-3.71-6.92Z", "#0077FF") },
        ["youtube"] = new[] { ("M23.498 6.186a3.016 3.016 0 0 0-2.122-2.136C19.505 3.545 12 3.545 12 3.545s-7.505 0-9.377.505A3.017 3.017 0 0 0 .502 6.186C0 8.07 0 12 0 12s0 3.93.502 5.814a3.016 3.016 0 0 0 2.122 2.136c1.871.505 9.376.505 9.376.505s7.505 0 9.377-.505a3.015 3.015 0 0 0 2.122-2.136C24 15.93 24 12 24 12s0-3.93-.502-5.814zM9.545 15.568V8.432L15.818 12l-6.273 3.568z", "#FF0000"), ("M9.545 15.568V8.432L15.818 12z", "#FFFFFF") },
    };

    /// <summary>Marks whose official file is not drawn in a 24×24 box: their own viewBox (width, height), scaled uniformly and centred in 24×24.</summary>
    private static readonly Dictionary<string, (double W, double H)> MarkBoxes = new() { ["discord"] = (126.644, 96) };

    public static bool Has(string id) => Marks.ContainsKey(id) || id == "dzen";

    /// <summary>The mark at a size (null if Design has not given that platform's file yet).</summary>
    public static FrameworkElement? Icon(string id, double size = 20)
    {
        if (id == "dzen") // Dzen is not in the icon set: its own picture from dzen.ru (Design 01.12), radius 6, never recoloured
        {
            var img = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/brand-dzen.png"));
            return new Border { Width = size + 3, Height = size + 3, CornerRadius = new CornerRadius(6 * (size + 3) / 24), Background = new ImageBrush(img) { Stretch = Stretch.Uniform } };
        }
        if (!Marks.TryGetValue(id, out var parts)) return null;
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (var (p, fill) in parts)
        {
            Geometry g = Geometry.Parse(p);
            if (MarkBoxes.TryGetValue(id, out var vb)) // only a uniform scale and a shift: the official shape stays as it is
            {
                var k = 24 / Math.Max(vb.W, vb.H);
                g = new GeometryGroup { Children = { g }, Transform = new MatrixTransform(k, 0, 0, k, (24 - vb.W * k) / 2, (24 - vb.H * k) / 2) };
            }
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = g, Fill = (Brush)new BrushConverter().ConvertFromString(fill)! });
        }
        return new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform, Child = canvas };
    }

    /// <summary>Our channels to follow, by the launcher language: RU — Telegram, YouTube, VK, Dzen; EN — Telegram, YouTube,
    /// Instagram, TikTok, Facebook (a platform shows once Design has put its official mark).</summary>
    public static IEnumerable<(string Id, string Name, string Url)> Channels()
    {
        if (Loc.Lang == "en")
        {
            // 11.12 (Funky): no Telegram for the English audience once Discord is on; Discord first, with its official mark (Design 11.12)
            if (!Catalog.DiscordOn) yield return ("telegram", "Telegram", AppConfig.TelegramEnUrl);
            else yield return ("discord", "Discord", Catalog.Social.DiscordEn);
            yield return ("youtube", "YouTube", Catalog.YouTube);
            if (Catalog.Social.Instagram.Length > 0) yield return ("instagram", "Instagram", Catalog.Social.Instagram);
            if (Catalog.Social.TikTok.Length > 0) yield return ("tiktok", "TikTok", Catalog.Social.TikTok);
            yield return ("facebook", "Facebook", "https://www.facebook.com/profile.php?id=61596649450026");
        }
        else
        {
            yield return ("telegram", "Telegram", AppConfig.Telegram);
            yield return ("youtube", "YouTube", Catalog.YouTube);
            yield return ("vk", "VK", "https://vk.ru/club243387744");
            yield return ("dzen", "Дзен", "https://dzen.ru/id/6afccd95afaa4c74b7261442");
        }
    }

    /// <summary>Design r3 (Funky 01.12, 19+26): round 44 px buttons (white 8 % fill, white 12 % edge) with the 21 px mark,
    /// no captions (the name on hover); under a thin line "Site · GitHub ⭐ give it a star" (+ "About ›" outside the About page).</summary>
    public static StackPanel Follow(Action? about = null)
    {
        var box = new StackPanel();
        var row = new WrapPanel();
        foreach (var (id, name, url) in Channels())
        {
            if (Icon(id, 21) is not { } ic) continue; // no official mark for a platform: it is not drawn (never a word or a stand-in)
            var b = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Margin = new Thickness(0, 0, 10, 8), ToolTip = name, Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                Child = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = ic } };
            var u = url;
            b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
            b.MouseLeave += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            b.MouseLeftButtonUp += (_, _) => PlayService.OpenUrl(u);
            row.Children.Add(b);
        }
        box.Children.Add(row);
        box.Children.Add(new Border { Height = 1, Background = Application.Current.TryFindResource("Line") as Brush, Margin = new Thickness(0, 6, 0, 12) });
        var t = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap };
        var cyan = Application.Current.TryFindResource("Cyan") as Brush;
        var muted = Application.Current.TryFindResource("Muted") as Brush;
        System.Windows.Documents.Hyperlink Link(string text, Action click)
        {
            var h = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text)) { Foreground = cyan, TextDecorations = null, FontWeight = FontWeights.SemiBold };
            h.Click += (_, _) => click();
            return h;
        }
        var en = Loc.Lang == "en";
        t.Inlines.Add(Link(en ? "Website" : "Сайт", () => PlayService.OpenUrl(SiteLinks.Home)));
        t.Inlines.Add(new System.Windows.Documents.Run(" · ") { Foreground = muted });
        t.Inlines.Add(Link("GitHub", () => PlayService.OpenUrl(AppConfig.GitHubUrl)));
        t.Inlines.Add(new System.Windows.Documents.Run(en ? " ⭐ give it a star" : " ⭐ поставь звезду") { Foreground = muted });
        if (about != null)
        {
            t.Inlines.Add(new System.Windows.Documents.Run(" · ") { Foreground = muted });
            t.Inlines.Add(Link(en ? "About: the full story ›" : "О проекте: всё подробно ›", about));
        }
        box.Children.Add(t);
        return box;
    }
}
