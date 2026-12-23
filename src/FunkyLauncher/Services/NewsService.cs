// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net.Http;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

public sealed record NewsPost(DateTimeOffset? Date, string Text, string Url)
{
    /// <summary>The news picture on our site; "" if none.</summary>
    public string Image { get; init; } = "";
    /// <summary>The picture itself, downloaded once with the post.</summary>
    public System.Windows.Media.ImageSource? Picture { get; init; }
}

/// <summary>
/// the feed of funkylauncher.com,
/// /feed/news-ru.json and /feed/news-en.json. The request
/// carries nothing about the player: a plain GET of the file and of the pictures, user agent "FunkyLauncher". The last
/// good file and its pictures are kept, so the home shows them at once and when the site does not answer. Older
/// launchers keep reading Telegram; the Nexus version shows no feed.
/// </summary>
public static class NewsService
{
    public const string Site = "https://funkylauncher.com";

    public static string Lang => Loc.Lang == "en" ? "en" : "ru";
    public static string FeedUrl(string lang) => $"{Site}/feed/news-{lang}.json";
    /// <summary>The site's own news list page in that language ("All news").</summary>
    public static string ListUrl(string lang) => lang == "en" ? Site + "/en/news/" : Site + "/novosti/";

    /// <summary>Developer tests only: FUNKYLAUNCHER_NEWS_LOCAL=&lt;a copy of the site&gt; answers our site's addresses from that folder.</summary>
    internal static string? LocalSite =>
        !AppConfig.NexusEdition && Environment.GetEnvironmentVariable("FUNKYLAUNCHER_NEWS_LOCAL") is { Length: > 0 } d && Directory.Exists(d) ? d : null;

    internal static string CacheDir => Path.Combine(AppConfig.DataDir, "news");
    private static string CacheFile(string lang) => Path.Combine(CacheDir, $"news-{lang}.json");
    private static string PictureFile(string url) =>
        Path.Combine(CacheDir, "img", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(url)))[..24].ToLowerInvariant() + ".jpg");

    /// <summary>Only our site: anything else (another host, http) is never asked for.</summary>
    internal static bool Ours(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && (u.Host.Equals("funkylauncher.com", StringComparison.OrdinalIgnoreCase) || u.Host.Equals("www.funkylauncher.com", StringComparison.OrdinalIgnoreCase));

    internal sealed record Item(string Id, DateTime? Date, DateTime? Until, string Title, string Summary, string Url, string Image);

    /// <summary>The feed file, or null when it is not one (a broken file is never kept nor shown).</summary>
    internal static List<Item>? Parse(string json, string lang)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("format", out var f) || f.ValueKind != JsonValueKind.Number || f.GetInt32() != 1) return null;
            if (!root.TryGetProperty("lang", out var l) || l.GetString() != lang) return null;
            if (!root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return null;
            string S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
            DateTime? D(JsonElement e, string n) => DateTime.TryParseExact(S(e, n), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var d) ? d : null;
            var res = new List<Item>();
            foreach (var e in items.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                var it = new Item(S(e, "id"), D(e, "date"), D(e, "until"), S(e, "title"), S(e, "summary"), S(e, "url"), S(e, "image"));
                if (it.Id.Length > 0 && it.Title.Length > 0) res.Add(it);
            }
            return res;
        }
        catch { return null; }
    }

    /// <summary>What the home shows: still current (until = the last day, the player's own date), with our picture.</summary>
    internal static IEnumerable<Item> Current(IEnumerable<Item> items, DateTime today) =>
        items.Where(x => (x.Until == null || today.Date <= x.Until.Value.Date) && Ours(x.Image));

    /// <summary>The news kept from the last time, at once and without the network.</summary>
    public static Task<List<NewsPost>> CachedAsync(int count, CancellationToken token) => LoadAsync(count, online: false, token);

    /// <summary>The news from the site; when the site does not answer, the kept ones. Throws only when there are none at all.</summary>
    public static Task<List<NewsPost>> LoadAsync(int count, CancellationToken token) => LoadAsync(count, online: true, token);

    private static async Task<List<NewsPost>> LoadAsync(int count, bool online, CancellationToken token)
    {
        if (AppConfig.NexusEdition) return new(); // no feed in the Nexus version
        var lang = Lang;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher");
        List<Item>? items = null;
        if (online)
            try
            {
                var json = await GetStringAsync(http, FeedUrl(lang), token);
                items = Parse(json, lang);
                if (items != null) { SafeFile.CreateDir(CacheDir); SafeFile.WriteAllText(CacheFile(lang), json); }
                else AppLog.Write("news: the site's file is not a feed, the kept one is shown");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex) { AppLog.Write("news: the site did not answer, the kept news are shown: " + ex.Message); }
        if (items == null)
            try { items = File.Exists(CacheFile(lang)) ? Parse(File.ReadAllText(CacheFile(lang)), lang) : null; } catch { items = null; }
        if (items == null) { if (online) throw new InvalidOperationException("no news"); return new(); }
        var res = new List<NewsPost>();
        foreach (var x in Current(items, DateTime.Now))
        {
            if (res.Count == count) break;
            // a news without a picture is not shown
            if (await PictureAsync(http, x.Image, online, token) is not { } pic) continue;
            DateTimeOffset? date = x.Date is { } d ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Local)) : null;
            var text = x.Summary.Length > 0 ? x.Title + "\n" + (x.Summary.Length > 220 ? x.Summary[..220].TrimEnd() + "…" : x.Summary) : x.Title;
            res.Add(new NewsPost(date, text, Ours(x.Url) ? x.Url : ListUrl(lang)) { Image = x.Image, Picture = pic });
        }
        return res;
    }

    // a local copy of the site answers for it entirely: a file it does not have is "the site did not answer" (the tests of that case)
    private static async Task<string> GetStringAsync(HttpClient http, string url, CancellationToken token) =>
        LocalSite == null ? await http.GetStringAsync(url, token)
        : LocalFile(url) is { } f ? await File.ReadAllTextAsync(f, token) : throw new HttpRequestException("no answer (local site copy)");

    private static string? LocalFile(string url)
    {
        if (LocalSite is not { } root || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        var f = Path.GetFullPath(Path.Combine(root, Uri.UnescapeDataString(u.AbsolutePath).TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        return f.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) && File.Exists(f) ? f : null;
    }

    private static async Task<System.Windows.Media.ImageSource?> PictureAsync(HttpClient http, string url, bool online, CancellationToken token)
    {
        if (!Ours(url)) return null;
        var kept = PictureFile(url);
        byte[]? bytes = null;
        if (online)
            try
            {
                bytes = LocalSite == null ? await http.GetByteArrayAsync(url, token)
                    : LocalFile(url) is { } f ? await File.ReadAllBytesAsync(f, token) : throw new HttpRequestException("no answer (local site copy)");
                SafeFile.CreateDir(Path.GetDirectoryName(kept)!);
                SafeFile.WriteAllBytes(kept, bytes);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex) { AppLog.Write("news picture: " + ex.Message); bytes = null; }
        try { bytes ??= File.Exists(kept) ? await File.ReadAllBytesAsync(kept, token) : null; } catch { bytes = null; }
        if (bytes == null) return null;
        try
        {
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit();
            bi.StreamSource = new MemoryStream(bytes);
            bi.DecodePixelWidth = 1280; // the 4K scale draws a news card ~1700 px wide
            bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch (Exception ex) { AppLog.Write("news picture: " + ex.Message); return null; }
    }
}
