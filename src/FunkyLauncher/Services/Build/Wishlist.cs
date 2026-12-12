// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №35 (free since 28.11, Funky; Design's variant 2) a wishlist: only the games the player added, one price in US dollars
/// and the discount, taken straight from the Steam and Xbox stores (no IsThereAnyDeal), only when the player presses a
/// button. Stores and countries are never named; no covers, no "buy", no referral links. One button per game:
/// "Discounts in Telegram" → our @FunkyDiscountBot. The list stays on this PC (nothing goes to our server). Legal 27.11.
/// Not in the Nexus version.
/// </summary>
public static class Wishlist
{
    public const string Bot = "https://t.me/FunkyDiscountBot";

    /// <summary>01.12 Funky (14), the Bots' format: ?start=s&lt;Steam appid&gt; opens the game's card in the bot at once;
    /// no Steam id — the bot without a parameter. Only the store id goes into the link.</summary>
    public static string BotFor(WishGame g) =>
        g.Steam.Length is > 0 and <= 12 && g.Steam.All(char.IsAsciiDigit) ? Bot + "?start=s" + g.Steam : Bot;

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.Add("wish", "♡", () => Ui.T("Скидки на игры", "Game deals"),
            () => Ui.T("Игры, которые ты добавил сам: цена в долларах и скидка. Лаунчер ничего не покупает.", "Games you added yourself: the price in dollars and the discount. The launcher buys nothing."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "community");
    }

    private static HttpClient Http()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher/" + AppConfig.Version);
        return h;
    }

    private static string Norm(string x) => new(x.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Search by name in both stores; the same title from both becomes one game.</summary>
    public static async Task<List<WishGame>> SearchAsync(string q)
    {
        using var h = Http();
        var list = new List<WishGame>();
        try
        {
            var o = JsonNode.Parse(await h.GetStringAsync("https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=" + Uri.EscapeDataString(q)));
            foreach (var it in (o?["items"] as JsonArray)?.OfType<JsonObject>().Take(8) ?? Enumerable.Empty<JsonObject>())
                if (it["type"]?.GetValue<string>() == "app")
                    list.Add(new WishGame { Title = it["name"]?.GetValue<string>() ?? "", Steam = it["id"]?.ToString() ?? "" });
        }
        catch (Exception ex) { BuildTools.Log("wish search steam: " + ex.Message); }
        try
        {
            var o = JsonNode.Parse(await h.GetStringAsync("https://displaycatalog.mp.microsoft.com/v7.0/productFamilies/autosuggest?market=US&languages=en-US&productFamilyNames=Games&query=" + Uri.EscapeDataString(q)));
            foreach (var r in (o?["Results"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
                foreach (var p in (r["Products"] as JsonArray)?.OfType<JsonObject>().Take(8) ?? Enumerable.Empty<JsonObject>())
                {
                    var title = p["Title"]?.GetValue<string>() ?? "";
                    var id = p["ProductId"]?.GetValue<string>() ?? "";
                    if (title.Length == 0 || id.Length == 0) continue;
                    if (list.FirstOrDefault(x => Norm(x.Title) == Norm(title)) is { } same) { if (same.Xbox.Length == 0) same.Xbox = id; }
                    else list.Add(new WishGame { Title = title, Xbox = id });
                }
        }
        catch (Exception ex) { BuildTools.Log("wish search xbox: " + ex.Message); }
        return list.Where(x => x.Title.Length > 0).Take(10).ToList();
    }

    private static async Task<(decimal Now, decimal Old)?> SteamPriceAsync(HttpClient h, string id)
    {
        var o = JsonNode.Parse(await h.GetStringAsync($"https://store.steampowered.com/api/appdetails?cc=us&filters=price_overview&appids={id}"));
        var p = o?[id]?["data"]?["price_overview"];
        if (p == null) return null;
        return (p["final"]!.GetValue<int>() / 100m, p["initial"]!.GetValue<int>() / 100m);
    }

    private static async Task<(decimal Now, decimal Old)?> XboxPriceAsync(HttpClient h, string id)
    {
        var o = JsonNode.Parse(await h.GetStringAsync($"https://displaycatalog.mp.microsoft.com/v7.0/products?market=US&languages=en-US&bigIds={Uri.EscapeDataString(id)}"));
        foreach (var s in (o?["Products"]?[0]?["DisplaySkuAvailabilities"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
            foreach (var a in (s["Availabilities"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
            {
                var actions = (a["Actions"] as JsonArray)?.Select(x => x?.GetValue<string>()).ToList() ?? new();
                if (!actions.Contains("Purchase") || !actions.Contains("Browse")) continue;
                var p = a["OrderManagementData"]?["Price"];
                if (p == null || p["CurrencyCode"]?.GetValue<string>() != "USD") continue;
                return (p["ListPrice"]!.GetValue<decimal>(), Math.Max(p["ListPrice"]!.GetValue<decimal>(), p["MSRP"]?.GetValue<decimal>() ?? 0));
            }
        return null;
    }

    /// <summary>Prices of every game on the list (by the button): the lower one of the two stores; which store is never kept.</summary>
    public static async Task RefreshAsync()
    {
        using var h = Http();
        foreach (var g in BuildData.Current.Wish.ToList())
        {
            var found = new List<(decimal Now, decimal Old)>();
            try { if (g.Steam.Length > 0 && await SteamPriceAsync(h, g.Steam) is { } s) found.Add(s); } catch (Exception ex) { BuildTools.Log("wish price steam: " + ex.Message); }
            try { if (g.Xbox.Length > 0 && await XboxPriceAsync(h, g.Xbox) is { } x) found.Add(x); } catch (Exception ex) { BuildTools.Log("wish price xbox: " + ex.Message); }
            if (found.Count == 0) continue;
            var best = found.MinBy(x => x.Now);
            g.Price = best.Now; g.Old = best.Old; g.Checked = DateTime.Now;
        }
        BuildData.Save();
        BuildTools.Log("wish prices: " + BuildData.Current.Wish.Count);
    }

    private static string Usd(decimal v) => "$" + v.ToString("0.00", CultureInfo.InvariantCulture);

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var d = BuildData.Current;
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 4);

        // style v5 (Design launcher_wish, Funky "да, берём" 01.12): "My list" with "Update prices ›" on top, the search inside the card
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        // Design 11.12: the text below names "Discounts in Telegram" and "Update prices", so both are on screen at once as glass
        // buttons, also with an empty list ("Update prices" is off then: nothing to update). With games on the list each row
        // has its own "Discounts in Telegram", so the general one is only for the empty list. Telegram only in Russian.
        var headButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (d.Wish.Count == 0 && Core.Loc.Lang != "en")
            headButtons.Children.Add(Ui.Button(Ui.T("Скидки в Telegram", "Discounts in Telegram"), () => { try { Process.Start(new ProcessStartInfo(Bot) { UseShellExecute = true }); } catch { } }));
        async void Update()
        {
            status.Text = Ui.T("Обновляю цены…", "Updating prices…");
            await RefreshAsync();
            Fill(root);
        }
        var upd = Ui.Button(Ui.T("Обновить цены", "Update prices"), Update);
        upd.Margin = new Thickness(0);
        upd.IsEnabled = d.Wish.Count > 0;
        headButtons.Children.Add(upd);
        DockPanel.SetDock(headButtons, Dock.Right);
        head.Children.Add(headButtons);
        // iOS style (Design 11.12): the group head in small capitals
        var listHead = Ui.Title(Ui.T("Мой список", "My list"));
        listHead.Margin = new Thickness(0); listHead.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(listHead);
        root.Children.Add(head);
        // Funky 01.12 (24): what this is and how it works, in two lines
        root.Children.Add(new TextBlock { Text = Ui.T("Добавь игры, которые хочешь купить, лаунчер покажет цену и скидку. Хочешь узнать, когда подешевеет, жми «Скидки в Telegram», бот напишет сам.",
            "Add the games you want to buy, the launcher shows the price and the discount."),
            FontSize = 12.5, FontWeight = FontWeights.Light, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text2, Margin = new Thickness(0, 0, 0, 14) });

        // find and add
        var search = new TextBox { Height = 39, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), ToolTip = Ui.T("Название игры", "Game title") };
        var found = new StackPanel();
        async void Find()
        {
            found.Children.Clear();
            if (search.Text.Trim().Length < 2) return;
            status.Text = Ui.T("Ищу…", "Searching…");
            var res = await SearchAsync(search.Text.Trim());
            status.Text = res.Count == 0 ? Ui.T("Ничего не нашлось.", "Nothing found.") : "";
            foreach (var g in res)
            {
                var have = d.Wish.Any(x => Norm(x.Title) == Norm(g.Title));
                var b = Ui.Button((have ? "✓ " : "+ ") + g.Title, () =>
                {
                    if (d.Wish.Any(x => Norm(x.Title) == Norm(g.Title))) return;
                    d.Wish.Add(g); BuildData.Save(); BuildTools.Log("wish add"); Fill(root);
                }, height: 28);
                b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 4);
                found.Children.Add(b);
            }
        }
        search.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Find(); };
        var find = Ui.Button(Ui.T("Найти игру", "Find a game"), Find, primary: true); // the one main pill of the page
        find.Margin = new Thickness(0);
        var searchRow = new DockPanel();
        DockPanel.SetDock(find, Dock.Right);
        searchRow.Children.Add(find);
        var hint = new TextBlock { Text = Ui.T("Название игры, например Cyberpunk 2077", "Game title, e.g. Cyberpunk 2077"), Foreground = Ui.Secondary, FontSize = 13, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        search.TextChanged += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var searchHost = new Grid { Margin = new Thickness(0, 0, 10, 0) };
        search.Margin = new Thickness(0);
        searchHost.Children.Add(search);
        searchHost.Children.Add(hint);
        searchRow.Children.Add(searchHost);
        root.Children.Add(searchRow);
        root.Children.Add(found);
        root.Children.Add(status);
        root.Children.Add(new Border { Height = 1, Background = (Brush)Application.Current.FindResource("Line"), Margin = new Thickness(0, 12, 0, 0) });
        if (d.Wish.Count == 0) root.Children.Add(Ui.Text(Ui.T("Пусто: найди игру выше.", "Empty: find a game above."), top: 4));
        Color[] colors = { Views.ThemeColors.ResColor("WishTile1"), Views.ThemeColors.ResColor("WishTile2"), Views.ThemeColors.ResColor("WishTile3"), Views.ThemeColors.ResColor("WishTile4"), Views.ThemeColors.ResColor("WishTile5") };
        foreach (var g in d.Wish)
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            var tile = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 14, 0),
                Background = new LinearGradientBrush(colors[Math.Abs(g.Title.GetHashCode()) % colors.Length], Views.ThemeColors.ResColor("WishTileEnd"), 45),
                Child = new TextBlock { Text = g.Title.Length > 0 ? g.Title[..1].ToUpperInvariant() : "?", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Views.ThemeColors.Res("WishTileText"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            DockPanel.SetDock(tile, Dock.Left);
            row.Children.Add(tile);
            var del = Ui.Button("✕", () => { d.Wish.Remove(g); BuildData.Save(); Fill(root); }, height: 34);
            del.Width = 32; del.Padding = new Thickness(0); del.Margin = new Thickness(10, 0, 0, 0);
            del.ToolTip = Ui.T("Убрать из списка", "Remove from the list");
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);
            var tg = Ui.Button(Ui.T("Скидки в Telegram", "Discounts in Telegram"), () => { try { Process.Start(new ProcessStartInfo(BotFor(g)) { UseShellExecute = true }); } catch { } }, height: 38); // style v5: a grey second button
            DockPanel.SetDock(tg, Dock.Right);
            if (Core.Loc.Lang != "en") row.Children.Add(tg); // English (Funky 11.12): no Telegram
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = g.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var price = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
            if (g.Price is decimal now)
            {
                var cut = g.Old is decimal old && old > now && old > 0 ? (int)Math.Round(100 * (old - now) / old) : 0;
                if (cut > 0) price.Children.Add(new TextBlock { Text = Usd(g.Old!.Value), FontSize = 12.5, Foreground = Ui.Muted, TextDecorations = TextDecorations.Strikethrough, Margin = new Thickness(0, 0, 8, 0) }); // Ui.Muted: the old price
                price.Children.Add(new TextBlock { Text = now == 0 ? Ui.T("бесплатно", "free") : Usd(now), FontSize = 12.5, Foreground = Ui.TextBrush, Margin = new Thickness(0, 0, 8, 0) });
                if (cut > 0) price.Children.Add(new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1, 6, 1), Background = Views.ThemeColors.Res("WishDiscountBg"),
                    Child = new TextBlock { Text = $"−{cut}%", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Views.ThemeColors.Res("WishDiscountText") } });
            }
            else price.Children.Add(new TextBlock { Text = Ui.T("цена появится после «Обновить цены»", "the price appears after \"Update prices\""), FontSize = 12, Foreground = Ui.Secondary });
            info.Children.Add(price);
            row.Children.Add(info);
            root.Children.Add(row);
            root.Children.Add(new Border { Height = 1, Background = Views.ThemeColors.Res("WishDivider") });
        }
        var last = d.Wish.Where(x => x.Checked != null).Select(x => x.Checked!.Value).DefaultIfEmpty().Max();
        root.Children.Add(Ui.Text(Ui.T("Цена в долларах, обновляется по кнопке «Обновить цены»", "The price is in US dollars and updates with \"Update prices\"") +
            (last != default ? Ui.T($" (последний раз {last:dd.MM HH:mm})", $" (last {last:dd.MM HH:mm})") : "") + ".", 12, top: 10));
        root.Children.Add(Ui.Text(Ui.T("Список хранится только на этом ПК. Цены лаунчер спрашивает у магазинов напрямую и только по кнопке: на наш сервер ничего не уходит.",
            "The list stays on this PC. The launcher asks the stores for prices directly and only by the button: nothing goes to our server."), 12, top: 2));
    }
}

public sealed class WishGame
{
    public string Title { get; set; } = "";
    /// <summary>Store ids to ask for the price (never shown).</summary>
    public string Steam { get; set; } = "";
    public string Xbox { get; set; } = "";
    public decimal? Price { get; set; }
    public decimal? Old { get; set; }
    public DateTime? Checked { get; set; }
}
