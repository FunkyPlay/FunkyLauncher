// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №34 (free since 28.11, Funky; Legal 27.11) voting: what Funky makes next. Free and tied to nothing (no donations, no
/// extra votes), only our ready answers, advisory ("Funky takes the votes into account and decides himself").
/// The server address is a setting (Settings.VoteServer; the bots team's server since 01.12, empty = off).
/// Nothing is sent until the player presses a button.
/// Not in the Nexus version.
/// </summary>
public static class Vote
{
    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.Add("vote", "✓", () => Ui.T("Голосование", "Voting"),
            () => Ui.T("Выбирай, что Funky сделает дальше. Один голос с лаунчера, бесплатно.", "Choose what Funky makes next. One vote per launcher, free."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "community");
    }

    private static string Server => (BuildTools.Settings.VoteServer ?? "").Trim().TrimEnd('/');
    public static bool On => Server.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>A random number of this launcher and its key — made only when the player first presses a button here.</summary>
    private static JsonObject Me()
    {
        var d = BuildData.Current;
        if (d.VoteInstall.Length == 0)
        {
            d.VoteInstall = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
            d.VoteKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            BuildData.Save();
        }
        return new JsonObject { ["install"] = d.VoteInstall, ["key"] = d.VoteKey, ["lang"] = Loc.Lang };
    }

    /// <param name="withMe">false: only the language goes (the list when the page opens — Legal: the launcher's number only on a press).</param>
    private static async Task<JsonNode> PostAsync(string path, JsonObject? extra = null, bool withMe = true)
    {
        if (!On) throw new InvalidOperationException(Ui.T("Голосование ещё не включено.", "Voting isn't switched on yet."));
        var body = withMe ? Me() : new JsonObject { ["lang"] = Loc.Lang };
        if (extra != null) foreach (var (k, v) in extra) body[k] = v?.DeepClone();
        using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher/" + AppConfig.Version);
        using var r = await h.PostAsync(Server + path, new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json"));
        if ((int)r.StatusCode == 429) throw new InvalidOperationException(Ui.T("Слишком часто: подожди пару минут и попробуй снова.", "Too often: wait a couple of minutes and try again.")); // the bots' limit: 60 per 10 min
        JsonNode? o = null;
        try { o = JsonNode.Parse(await r.Content.ReadAsStringAsync()); } catch { }
        if (!r.IsSuccessStatusCode || o?["ok"]?.GetValue<bool>() != true) throw new InvalidOperationException(o?["error"]?.GetValue<string>() ?? $"HTTP {(int)r.StatusCode}");
        return o!;
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        // style v5 (Design launcher_vote, Funky "да, берём" 01.12)
        // iOS style (Design 11.12): the group head in small capitals, the body text 13 light
        var top = Ui.Title(Ui.T("Что делаем дальше?", "What do we make next?"));
        top.Margin = new Thickness(0, 0, 0, 8);
        root.Children.Add(top);
        root.Children.Add(Ui.Text(Ui.T("Funky учтёт голоса, решает сам. Ни донат, ни что-то ещё не даёт лишних голосов.",
            "Funky takes the votes into account and decides himself. No donation or anything else gives extra votes."), 13, Ui.Text2, bottom: 14));
        if (!On)
        {
            root.Children.Add(Ui.Title(Ui.T("Скоро", "Soon")));
            root.Children.Add(Ui.Text(Ui.T("Голосование включится в одном из ближайших обновлений: здесь появятся вопрос и готовые варианты ответа.", "Voting is switched on in one of the next updates: a question with ready answers appears here.")));
            return;
        }
        // Funky 01.12 (31): no "Vote" button — the answers are big cards, a press on one sends the vote at once
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 6);
        var box = new StackPanel();
        root.Children.Add(box);
        root.Children.Add(status);
        root.Children.Add(Ui.Text(Ui.T("Нажатие на вариант отправит на наш сервер случайный номер лаунчера и язык, чтобы считать один голос с лаунчера. Имя и почта не нужны.",
            "A press on an answer sends our server a random launcher number and the language, to count one vote per launcher. No name or email."), 12, top: 8));
        _ = LoadAsync(box, status, null);
    }

    private static async Task LoadAsync(StackPanel box, TextBlock status, JsonNode? given)
    {
        status.Text = given == null ? Ui.T("Загружаю…", "Loading…") : "";
        try
        {
            var o = given ?? await PostAsync("/votes/list", withMe: false);
            status.Text = "";
            box.Children.Clear();
            var question = o["question"]?.GetValue<string>() ?? "";
            if (question.Length == 0) { box.Children.Add(Ui.Text(Ui.T("Сейчас голосования нет: следующее появится здесь.", "No vote right now: the next one appears here."), top: 8)); return; }
            var d = BuildData.Current;
            var mine = o["my"]?.ToString() is { Length: > 0 } m ? m : d.VoteMine;
            box.Children.Add(Ui.Heading(question)); // the question is the content: a heading, not a small group head
            var opts = (o["options"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
            var sum = opts.Sum(x => x["votes"]?.GetValue<int>() ?? 0);
            var total = o["total"]?.GetValue<int>() is int t && t >= sum ? t : sum;
            // the vote kept on this PC counts only while the server still has a vote for that answer (a reset poll forgets it)
            if (mine.Length > 0 && o["my"] == null && !opts.Any(x => x["id"]?.ToString() == mine && (x["votes"]?.GetValue<int>() ?? 0) > 0))
            { mine = ""; d.VoteMine = ""; BuildData.Save(); }
            var voted = mine.Length > 0 && opts.Any(x => x["id"]?.ToString() == mine);
            if (voted)
                box.Children.Add(new TextBlock { Text = "✓ " + Ui.T("Твой голос: ", "Your vote: ") + opts.First(x => x["id"]?.ToString() == mine)["title"] + Ui.T(". Можно поменять до конца голосования.", ". You can change it until the vote ends."),
                    FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("Ok"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
            foreach (var x in opts)
            {
                var id = x["id"]?.ToString() ?? "";
                var votes = x["votes"]?.GetValue<int>() ?? 0;
                var pct = total > 0 ? (int)Math.Round(100.0 * votes / total) : 0;
                var picked = id == mine;
                var grid = new Grid();
                var head = new DockPanel();
                // Design 11.12: a circle on the right, as a choice, so it is seen that a row can be pressed: empty, filled when picked
                var dot = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, StrokeThickness = picked ? 0 : 1.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Stroke = (System.Windows.Media.Brush)Application.Current.FindResource("Secondary"),
                    Fill = picked ? (System.Windows.Media.Brush)Application.Current.FindResource("BrandGradient") : System.Windows.Media.Brushes.Transparent };
                DockPanel.SetDock(dot, Dock.Right);
                head.Children.Add(dot);
                if (voted) { var pt = new TextBlock { Text = pct + "%", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(pt, Dock.Right); head.Children.Add(pt); }
                head.Children.Add(new TextBlock { Text = (picked ? "✓  " : "") + x["title"], FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                var inner = new StackPanel();
                inner.Children.Add(head);
                if (voted) // a bar under the name after the vote
                {
                    var track = new Grid { Height = 6, Margin = new Thickness(0, 10, 0, 0) };
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(pct, 0.001), GridUnitType.Star) });
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(100 - pct, 0.001), GridUnitType.Star) });
                    track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = (System.Windows.Media.Brush)Application.Current.FindResource(picked ? "BrandGradient" : "Text2"), Opacity = picked ? 1 : 0.35 });
                    var rest = new Border { CornerRadius = new CornerRadius(3), Background = Views.ThemeColors.Res("VoteTrackRest") };
                    Grid.SetColumn(rest, 1);
                    track.Children.Add(rest);
                    inner.Children.Add(track);
                }
                var card = new Border
                {
                    CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 10), Cursor = System.Windows.Input.Cursors.Hand, Child = inner,
                    Background = picked ? new System.Windows.Media.LinearGradientBrush(Views.ThemeColors.ResColor("VotePicked0"), Views.ThemeColors.ResColor("VotePicked1"), 0)
                                        : Views.ThemeColors.Res("VoteCardBg"),
                    BorderBrush = picked ? Views.ThemeColors.Res("SelectedBorder") : (System.Windows.Media.Brush)Application.Current.FindResource("Line"),
                    BorderThickness = new Thickness(1),
                };
                card.MouseEnter += (_, _) => { if (!picked) card.BorderBrush = Views.ThemeColors.Res("VoteCardHoverBorder"); };
                card.MouseLeave += (_, _) => { if (!picked) card.BorderBrush = (System.Windows.Media.Brush)Application.Current.FindResource("Line"); };
                card.MouseLeftButtonUp += async (_, _) =>
                {
                    if (picked) return;
                    status.Text = Ui.T("Отправляю голос…", "Sending the vote…");
                    try
                    {
                        var res = await PostAsync("/votes/vote", new JsonObject { ["option"] = id });
                        BuildData.Current.VoteMine = id; BuildData.Save(); BuildTools.Log("vote sent");
                        // the change shows at once: the answer's own numbers if it has them, else the list again (without the number)
                        await LoadAsync(box, status, res["options"] is JsonArray ? res : await PostAsync("/votes/list", withMe: false));
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                };
                box.Children.Add(card);
            }
            if (voted) box.Children.Add(Ui.Text(Ui.T("Всего голосов: ", "Total votes: ") + total, top: 2));
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }
}
