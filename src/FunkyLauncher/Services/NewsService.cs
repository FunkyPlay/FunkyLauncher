// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

public sealed record NewsPost(DateTimeOffset? Date, string Text, string Url)
{
    /// <summary>The post's picture (or a video's cover) on the channel page; "" if none (Design 01.12: shown on top of the card).</summary>
    public string Image { get; init; } = "";
    /// <summary>The picture itself, downloaded once with the post (02.12: a card made its own download on every open and stayed empty).</summary>
    public System.Windows.Media.ImageSource? Picture { get; init; }
}

/// <summary>Reads the latest posts from the public web page of the Telegram channel (t.me/s/...).</summary>
public static partial class NewsService
{
    [GeneratedRegex("<div class=\"tgme_widget_message_wrap.*?data-post=\"(?<post>[^\"]+)\"(?<body>.*?)(?=<div class=\"tgme_widget_message_wrap|$)", RegexOptions.Singleline)]
    private static partial Regex PostBlock();

    [GeneratedRegex("<div class=\"tgme_widget_message_text[^>]*>(?<text>.*?)</div>", RegexOptions.Singleline)]
    private static partial Regex TextBlock();

    [GeneratedRegex("<time datetime=\"(?<dt>[^\"]+)\"")]
    private static partial Regex TimeTag();

    [GeneratedRegex("tgme_widget_message_(?:photo_wrap|video_thumb)[^>]*?background-image:url\\('(?<img>https://[^']+)'\\)", RegexOptions.Singleline)]
    private static partial Regex Picture();

    [GeneratedRegex("<br\\s*/?>")]
    private static partial Regex Br();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    public static async Task<List<NewsPost>> LoadAsync(int count, CancellationToken token)
    {
        if (AppConfig.NexusEdition) return new(); // no Telegram news in the Nexus version
        if (Loc.Lang == "en") return new(); // 02.12: the feed (Russian) is not shown in English, so nothing is asked
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 FunkyLauncher");
        var html = await http.GetStringAsync("https://t.me/s/" + AppConfig.TelegramChannel, token);

        var posts = new List<NewsPost>();
        foreach (Match block in PostBlock().Matches(html))
        {
            var body = block.Groups["body"].Value;
            if (block.Value.Contains("service_message")) continue; // "Channel created", pinned, etc.
            var t = TextBlock().Match(body);
            if (!t.Success) continue;
            var text = WebUtility.HtmlDecode(Tag().Replace(Br().Replace(t.Groups["text"].Value, "\n"), "")).Trim();
            if (text.Length == 0) continue;
            if (text.Length > 220) text = text[..220].TrimEnd() + "…";
            var dt = TimeTag().Match(body);
            DateTimeOffset? date = dt.Success && DateTimeOffset.TryParse(dt.Groups["dt"].Value, out var d) ? d : null;
            var pic = Picture().Match(body);
            posts.Add(new NewsPost(date, text, "https://t.me/" + block.Groups["post"].Value) { Image = pic.Success ? WebUtility.HtmlDecode(pic.Groups["img"].Value) : "" });
        }
        // the page lists oldest first. Funky: a post without a picture is not shown — none on the page, or it did not load
        var res = new List<NewsPost>();
        foreach (var p in posts.AsEnumerable().Reverse().Where(p => p.Image.Length > 0))
        {
            if (res.Count == count) break;
            if (await PictureAsync(http, p.Image, token) is { } pic) res.Add(p with { Picture = pic });
        }
        return res;
    }

    private static async Task<System.Windows.Media.ImageSource?> PictureAsync(HttpClient http, string url, CancellationToken token)
    {
        try
        {
            var bytes = await http.GetByteArrayAsync(url, token);
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit();
            bi.StreamSource = new MemoryStream(bytes);
            bi.DecodePixelWidth = 1280; // 13.12: the 4K scale draws a news card ~1700 px wide, 640 was blurry (Telegram gives up to 1280)
            bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) { AppLog.Write("news picture: " + ex.Message); return null; }
    }
}
