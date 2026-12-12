// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №4 hero slots: saves of other heroes are moved aside (next to the save folder), so the game's list shows only
/// the hero you play now; one button switches. №5 save cards. №7 broken saves are checked before every start.
/// Nothing is deleted: saves are only moved between the save folder and the "FunkyLauncher-Heroes-…" folder beside it.
/// Free since 28.11 (Funky); not in the Nexus version.
/// </summary>
public static class Heroes
{
    private static StackPanel? _rootHeroes, _rootCards;
    private static string? _filter; // hero id shown in the list (null = all)

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.GameStarting += CheckBroken;
        BuildTools.GameExited += (_, _) => Refresh();
        BuildTools.Add("cards", "♛", () => Ui.T("Карточки сохранений", "Save cards"),
            () => Ui.T("Карточка каждого сохранения: герой, уровень, место, время в игре.", "A card for every save: hero, level, location, play time."),
            () => { var r = new StackPanel(); _rootCards = r; Fill(r, false); return r; }, "saves");
        BuildTools.Add("heroes", "☺", () => Ui.T("Мои герои", "My heroes"),
            () => Ui.T("Несколько прохождений: переключайся между героями.", "Several playthroughs: switch between your heroes."),
            () => { var r = new StackPanel(); _rootHeroes = r; Fill(r, true); return r; }, "saves");
    }

    public static void Refresh() => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        if (_rootHeroes != null) Fill(_rootHeroes, true);
        if (_rootCards != null) Fill(_rootCards, false);
    });

    /// <summary>"…\Saves" → "…\FunkyLauncher-Heroes-Saves": the same drive, so moving is instant.</summary>
    public static string StoreOf(string saveFolder)
    {
        var full = Path.GetFullPath(saveFolder).TrimEnd('\\');
        return Path.Combine(Path.GetDirectoryName(full)!, "FunkyLauncher-Heroes-" + Path.GetFileName(full));
    }

    // ---------- №7 ----------

    private static void CheckBroken(ModlistInfo m)
    {
        try
        {
            var bad = SaveReader.List(m.SaveFolder).Take(10).Where(s => s.Broken != null).ToList();
            if (bad.Count == 0) return;
            BuildTools.Log("broken saves: " + string.Join(", ", bad.Select(b => b.Name)));
            BuildTools.Notify(Ui.T("Есть повреждённое сохранение", "A damaged save found"),
                Ui.T($"«{bad[0].Name}»: {bad[0].Broken}. Не загружай его, верни из бэкапа: Библиотека → сборка → «Сохранения» → «Бэкапы» → «Вернуть одно».",
                     $"\"{bad[0].Name}\": {bad[0].Broken}. Don't load it, put it back from a backup: Library → the modlist → \"Saves\" → \"Backups\" → \"Put back one\"."));
        }
        catch (Exception ex) { BuildTools.Log("broken check: " + ex.Message); }
    }

    // ---------- №4 ----------

    private sealed record Hero(string Id, string Label, int Level, DateTime Last, int Count, bool Active);

    private static List<Hero> HeroesOf(List<SaveCard> active, List<SaveCard> stored)
    {
        Hero Make(IGrouping<string, SaveCard> g, bool on)
        {
            var newest = g.MaxBy(x => x.Date)!;
            return new Hero(g.Key, newest.Hero, g.Max(x => x.Level), newest.Date, g.Count(), on);
        }
        return active.Where(s => s.HeroId.Length > 0).GroupBy(s => s.HeroId).Select(g => Make(g, true))
            .Concat(stored.Where(s => s.HeroId.Length > 0).GroupBy(s => s.HeroId).Select(g => Make(g, false)))
            .OrderByDescending(h => h.Last).ToList();
    }

    /// <summary>A manual backup (never pruned) of the modlist's saves right now.</summary>
    public static async Task<BackupInfo?> SafetyBackupAsync(ModlistInfo m) =>
        Catalog.Find(m.Id) is { } ml ? await BackupService.CreateAsync(BuildTools.Settings, ml, BackupKind.Manual, CancellationToken.None) : null;

    /// <summary>Moves the saves of every hero except <paramref name="keep"/> aside (keep = null: all back).</summary>
    private static async Task SwitchAsync(ModlistInfo m, string? keep)
    {
        var folder = m.SaveFolder ?? throw new InvalidOperationException(Ui.T("Папка сохранений не найдена.", "Save folder not found."));
        if (Ui.GameRunning(m)) throw new InvalidOperationException(Ui.T("Сначала закрой игру.", "Close the game first."));
        await SafetyBackupAsync(m); // a safety copy of what is in the game's folder now
        await Task.Run(() => MoveHeroes(folder, keep));
        BuildTools.Log($"heroes {m.Id}: {(keep ?? "all")}");
    }

    /// <summary>The move itself (no checks, no backup): keep = hero id to leave in the game, null = everyone back.</summary>
    public static void MoveHeroes(string folder, string? keep)
    {
        var store = StoreOf(folder);
        // back: stored saves of the chosen hero (or everyone)
        foreach (var hero in Directory.Exists(store) ? Directory.GetDirectories(store) : Array.Empty<string>())
        {
            if (keep != null && !Path.GetFileName(hero).Equals(keep, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var e in Directory.EnumerateFileSystemEntries(hero).ToList()) Move(e, Path.Combine(folder, Path.GetFileName(e)));
            if (!Directory.EnumerateFileSystemEntries(hero).Any()) Directory.Delete(hero); // our own empty folder
        }
        if (keep == null) { if (Directory.Exists(store) && !Directory.EnumerateFileSystemEntries(store).Any()) Directory.Delete(store); return; }
        // aside: everyone else in the game's folder
        foreach (var s in SaveReader.List(folder).Where(s => s.HeroId.Length > 0 && !s.HeroId.Equals(keep, StringComparison.OrdinalIgnoreCase)))
        {
            var dir = Path.Combine(store, s.HeroId);
            Directory.CreateDirectory(dir);
            foreach (var p in s.Parts) Move(p, Path.Combine(dir, Path.GetFileName(p)));
        }
    }

    /// <summary>Moves a file or folder; never overwrites (a name clash keeps both).</summary>
    private static void Move(string from, string to)
    {
        if (File.Exists(to) || Directory.Exists(to))
            to = Path.Combine(Path.GetDirectoryName(to)!, Path.GetFileNameWithoutExtension(to) + "_" + DateTime.Now.ToString("HHmmss") + Path.GetExtension(to));
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    // ---------- panel ----------

    private static void Fill(StackPanel root, bool heroesPart)
    {
        root.Children.Clear();
        var m = BuildTools.Selected;
        if (m == null) { root.Children.Add(Ui.Text(Ui.T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library."))); return; }
        if (m.SaveFolder == null) { root.Children.Add(Ui.Text(Ui.T("Папка сохранений этой сборки не найдена: запусти игру хотя бы раз.", "This modlist's save folder isn't found: start the game once."))); return; }

        var active = SaveReader.List(m.SaveFolder);
        var store = StoreOf(m.SaveFolder);
        var stored = Directory.Exists(store) ? Directory.GetDirectories(store).SelectMany(SaveReader.List).ToList() : new();
        var heroes = HeroesOf(active, stored);
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 4, bottom: 4);

        async void Do(string? keep)
        {
            try { status.Text = Ui.T("Переключаю…", "Switching…"); await SwitchAsync(m, keep); _filter = keep; Refresh(); }
            catch (Exception ex) { status.Text = Ui.T("Не получилось: ", "Failed: ") + ex.Message; }
        }
        if (!heroesPart) { FillCards(root, active, stored, heroes); return; }

        root.Children.Add(Ui.Title(Ui.T("Герои: ", "Heroes: ") + m.Name));
        root.Children.Add(Ui.Text(Ui.T("«Играть этим героем»: в игре останутся только его сохранения, остальные лягут рядом в папку FunkyLauncher-Heroes. «Показать всех»: вернёт всё. Перед переключением делается бэкап. Ничего не удаляется.",
            "\"Play this hero\": only their saves stay in the game, the rest go to the FunkyLauncher-Heroes folder beside it. \"Show everyone\" puts all back. A backup is made before switching. Nothing is deleted."), bottom: 6));
        root.Children.Add(status);
        if (heroes.Count == 0) root.Children.Add(Ui.Text(Ui.T("Сохранений пока нет.", "No saves yet.")));
        foreach (var h in heroes)
        {
            var box = new StackPanel();
            box.Children.Add(new TextBlock
            {
                Text = (h.Active ? "● " : "○ ") + h.Label + (h.Level > 0 ? Ui.T($" · ур. {h.Level}", $" · lvl {h.Level}") : ""),
                FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = h.Active ? Ui.TextBrush : Ui.Muted,
            });
            box.Children.Add(Ui.Text((h.Active ? Ui.T("в игре", "in the game") : Ui.T("отложен", "set aside")) +
                Ui.T($" · сохранений: {h.Count} · последнее {h.Last:dd.MM.yyyy HH:mm}", $" · saves: {h.Count} · last {h.Last:dd.MM.yyyy HH:mm}"), 12.5, top: 2));
            var onlyThis = heroes.Count(x => x.Active) == 1 && h.Active && stored.Count > 0;
            box.Children.Add(Ui.Row(
                Ui.Button(onlyThis ? Ui.T("✓ Играешь этим героем", "✓ Playing this hero") : Ui.T("Играть этим героем", "Play this hero"), () => Do(h.Id), primary: onlyThis, height: 30)));
            root.Children.Add(Ui.Card(box));
        }
        if (stored.Count > 0) root.Children.Add(Ui.Row(Ui.Button(Ui.T("Показать всех героев в игре", "Show every hero in the game"), () => Do(null))));
    }

    private static void FillCards(StackPanel root, List<SaveCard> active, List<SaveCard> stored, List<Hero> heroes)
    {
        if (heroes.Count > 1)
        {
            var filters = Ui.Row(Ui.Button((_filter == null ? "✓ " : "") + Ui.T("Все герои", "All heroes"), () => { _filter = null; Fill(root, false); }, primary: _filter == null, height: 30));
            foreach (var h in heroes.Take(6))
                filters.Children.Add(Ui.Button((_filter == h.Id ? "✓ " : "") + h.Label + (h.Level > 0 ? Ui.T($" · ур. {h.Level}", $" · lvl {h.Level}") : ""), // Advisor 12.12: four "Corpo, fem." looked the same
                    () => { _filter = h.Id; Fill(root, false); }, primary: _filter == h.Id, height: 30));
            root.Children.Add(filters);
            root.Children.Add(new Border { Height = 8 });
        }
        var shown = active.Concat(stored).Where(s => _filter == null || s.HeroId == _filter).OrderByDescending(s => s.Date).ToList();
        var broken = active.Count(s => s.Broken != null);
        root.Children.Add(Ui.Title(Ui.T("Сохранения", "Saves") + $" ({shown.Count})"));
        root.Children.Add(Ui.Text(broken == 0
            ? Ui.T("✓ Повреждённых сохранений в игре нет. Проверка идёт сама перед каждым запуском.", "✓ No damaged saves in the game. Checked automatically before every start.")
            : Ui.T($"⚠ Повреждённых: {broken}. Не загружай их: верни из бэкапа («Бэкапы» → «Вернуть одно»).", $"⚠ Damaged: {broken}. Don't load them: put them back from a backup (\"Backups\" → \"Put back one\")."),
            12.5, broken == 0 ? Ui.Cyan : Ui.Warn, bottom: 6));
        foreach (var s in shown.Take(24)) root.Children.Add(Card(s, stored.Contains(s)));
        if (shown.Count > 24) root.Children.Add(Ui.Text(Ui.T($"Показаны последние 24 из {shown.Count}.", $"Showing 24 of {shown.Count}."), 12));
    }

    private static UIElement Card(SaveCard s, bool aside)
    {
        var grid = new DockPanel();
        var img = new Image { Width = 160, Height = 90, Stretch = Stretch.UniformToFill };
        var shot = new Border { Child = img, Width = 160, Height = 90, CornerRadius = new CornerRadius(8), ClipToBounds = true, Margin = new Thickness(0, 0, 14, 0), Background = Views.ThemeColors.Res("HeroShotBg") };
        DockPanel.SetDock(shot, Dock.Left);
        grid.Children.Add(shot);
        // pictures load in the background: the list appears at once
        Task.Run(() => s.LoadShot(240)).ContinueWith(t => { if (t.Result != null) img.Source = t.Result; }, TaskScheduler.FromCurrentSynchronizationContext());

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = (s.Broken != null ? "⚠ " : "") + s.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var line1 = string.Join(" · ", new[] { s.Hero, s.Level > 0 ? Ui.T($"ур. {s.Level}", $"lvl {s.Level}") : "", s.Location }.Where(x => x.Length > 0));
        if (line1.Length > 0) info.Children.Add(Ui.Text(line1, 12.5, Ui.TextBrush, top: 2));
        var line2 = string.Join(" · ", new[]
        {
            s.Date.ToString("dd.MM.yyyy HH:mm"),
            s.PlayTime > TimeSpan.Zero ? Ui.T("в игре ", "played ") + Ui.Hours(s.PlayTime) : "",
            s.Extra, aside ? Ui.T("отложено", "set aside") : "",
        }.Where(x => x.Length > 0));
        info.Children.Add(Ui.Text(line2, 12, top: 2));
        if (s.Broken != null) info.Children.Add(Ui.Text(Ui.T("Повреждено: ", "Damaged: ") + s.Broken, 12, Ui.Warn, top: 2));
        grid.Children.Add(info);
        return Ui.Card(grid);
    }
}
