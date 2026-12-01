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

    private static async Task<JsonNode> PostAsync(string path, JsonObject? extra = null)
    {
        if (!On) throw new InvalidOperationException(Ui.T("Голосование ещё не включено.", "Voting isn't switched on yet."));
        var body = Me();
        if (extra != null) foreach (var (k, v) in extra) body[k] = v?.DeepClone();
        using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher/" + AppConfig.Version);
        using var r = await h.PostAsync(Server + path, new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json"));
        JsonNode? o = null;
        try { o = JsonNode.Parse(await r.Content.ReadAsStringAsync()); } catch { }
        if (!r.IsSuccessStatusCode || o?["ok"]?.GetValue<bool>() != true) throw new InvalidOperationException(o?["error"]?.GetValue<string>() ?? $"HTTP {(int)r.StatusCode}");
        return o!;
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        // style v5 (Design launcher_vote, Funky "да, берём" 01.12)
        root.Children.Add(new TextBlock { Text = Ui.T("Что делаем дальше?", "What do we make next?"), FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 22, Margin = new Thickness(0, 0, 0, 8) });
        root.Children.Add(Ui.Text(Ui.T("Funky учтёт голоса, решает сам. Ни донат, ни что-то ещё не даёт лишних голосов.",
            "Funky takes the votes into account and decides himself. No donation or anything else gives extra votes."), 14, Ui.TextBrush, bottom: 14));
        if (!On)
        {
            root.Children.Add(Ui.Title(Ui.T("Скоро", "Soon")));
            root.Children.Add(Ui.Text(Ui.T("Голосование включится в одном из ближайших обновлений — здесь появятся вопрос и готовые варианты ответа.", "Voting is switched on in one of the next updates — a question with ready answers appears here.")));
            return;
        }
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 6);
        var box = new StackPanel();
        var show = Ui.Button(Ui.T("Показать голосование", "Show the vote"), async () => await LoadAsync(box, status), primary: true, height: 46);
        show.Style = (Style)Application.Current.FindResource("MainButton"); show.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(show);
        root.Children.Add(Ui.Text(Ui.T("По нажатию отправим на наш сервер случайный номер лаунчера и язык — чтобы считать один голос с лаунчера. Имя и почта не нужны.",
            "On press we send our server a random launcher number and the language — to count one vote per launcher. No name or email."), 12, top: 4));
        root.Children.Add(box);
        root.Children.Add(status);
    }

    private static async Task LoadAsync(StackPanel box, TextBlock status)
    {
        box.Children.Clear();
        status.Text = Ui.T("Загружаю…", "Loading…");
        try
        {
            var o = await PostAsync("/votes/list");
            status.Text = "";
            var question = o["question"]?.GetValue<string>() ?? "";
            var mine = o["my"]?.GetValue<string>();
            if (question.Length == 0) { box.Children.Add(Ui.Text(Ui.T("Сейчас голосования нет — следующее появится здесь.", "No vote right now — the next one appears here."), top: 8)); return; }
            box.Children.Add(new Border { Height = 10 });
            box.Children.Add(Ui.Title(question));
            var opts = (o["options"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
            var total = Math.Max(1, opts.Sum(x => x["votes"]?.GetValue<int>() ?? 0));
            foreach (var x in opts)
            {
                var id = x["id"]?.ToString() ?? "";
                var votes = x["votes"]?.GetValue<int>() ?? 0;
                var picked = id == mine;
                var b = Ui.Button((picked ? "✓ " : "") + $"{x["title"]}  ·  {100 * votes / total}%", async () =>
                {
                    try { await PostAsync("/votes/vote", new JsonObject { ["option"] = id }); BuildTools.Log("vote sent"); await LoadAsync(box, status); }
                    catch (Exception ex) { status.Text = ex.Message; }
                }, primary: picked, height: 34);
                b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 6);
                box.Children.Add(b);
            }
            box.Children.Add(Ui.Text(Ui.T("Один голос с лаунчера, передумать можно до конца голосования.", "One vote per launcher; you can change it until the vote ends."), 12, top: 4));
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }
}
