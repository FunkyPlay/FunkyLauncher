// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №26 (free since 28.11, Funky) screenshot gallery on the modlist page (the Gallery tab): Funky Screen, saved frames,
/// Windows Screenshots, Xbox Game Bar, NVIDIA — this game's pictures first, by date, with search. Only reads.
/// Not in the Nexus version.
/// </summary>
public static class Gallery
{
    private static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".jxr" };

    public sealed record Shot(string File, string Game, DateTime Date);

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.Add("gallery", "▣", () => Ui.T("Галерея", "Gallery"),
            () => Ui.T("Скриншоты этой игры по датам — из Funky Скрин, Windows, Xbox Game Bar и NVIDIA.", "This game's screenshots by date — from Funky Screen, Windows, Xbox Game Bar and NVIDIA."),
            () => { var r = new StackPanel(); Fill(r, true, 0, ""); return r; }, "gallery");
    }

    public static IEnumerable<string> Roots()
    {
        var pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var vids = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        string? funky = null, frames = null;
        try { funky = FunkyScreen.ShotsDir; frames = Clipper.FramesDir; } catch { }
        return new[] { funky, frames, Path.Combine(pics, "Screenshots"), Path.Combine(vids, "Captures"), Path.Combine(vids, "NVIDIA"), Path.Combine(pics, "NVIDIA") }
            .OfType<string>().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    // "Cyberpunk 2077 2026-11-19 17-24-05.png" (Game Bar) → "Cyberpunk 2077"; "Funky 2026-…" → Funky Screen
    private static readonly Regex DatePart = new(@"[\s_-]*(\d{4}[-._]\d{2}[-._]\d{2}|\d{8}|\(\d+\)|Screenshot).*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string GameOf(string file, string root)
    {
        var parts = Path.GetRelativePath(root, file).Split('\\');
        if (parts.Length > 1) return parts[0]; // NVIDIA: one folder per game
        var name = DatePart.Replace(Path.GetFileNameWithoutExtension(file), "").Trim();
        if (name.Length == 0 || name.Equals("Funky", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Снимок экрана", StringComparison.OrdinalIgnoreCase))
            return Path.GetFileName(root.TrimEnd('\\'));
        return name;
    }

    public static List<Shot> Scan()
    {
        var list = new List<Shot>();
        foreach (var r in Roots())
            try
            {
                foreach (var f in new DirectoryInfo(r).EnumerateFiles("*", SearchOption.AllDirectories))
                    if (ImageExt.Contains(f.Extension.ToLowerInvariant()) && !f.Name.Contains(".tmp"))
                        list.Add(new Shot(f.FullName, GameOf(f.FullName, r), f.LastWriteTime));
            }
            catch { }
        return list.OrderByDescending(s => s.Date).ToList();
    }

    /// <summary>A picture's game name matches the modlist's game ("Cyberpunk 2077" ↔ "Cyberpunk2077", case and spaces ignored).</summary>
    public static bool OfGame(Shot s, string game)
    {
        static string N(string x) => new(x.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        var a = N(s.Game); var b = N(game);
        return a.Length > 2 && b.Length > 2 && (a.Contains(b) || b.Contains(a));
    }

    private static BitmapSource? Thumb(string file)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 240; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.UriSource = new Uri(file); bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    private static void Fill(StackPanel root, bool onlyGame, int days, string query)
    {
        root.Children.Clear();
        var m = BuildTools.Selected;
        root.Children.Add(Ui.Text(Ui.T("Ищу скриншоты…", "Looking for screenshots…"), 12.5, Ui.Cyan));
        Task.Run(Scan).ContinueWith(t =>
        {
            root.Children.Clear();
            var all = t.Result;
            var game = m?.Game ?? "";
            var mine = all.Where(s => OfGame(s, game)).ToList();
            if (all.Count == 0) { root.Children.Add(Ui.Text(Ui.T("Скриншотов пока нет. Делай их клавишами Funky Скрин или Win+Alt+PrtScn.", "No screenshots yet. Take them with Funky Screen keys or Win+Alt+PrtScn."))); return; }

            var top = new WrapPanel();
            void Btn(string text, bool on, Action a) { var b = Ui.Button((on ? "✓ " : "") + text, a, primary: on, height: 30); b.Margin = new Thickness(0, 0, 8, 6); top.Children.Add(b); }
            Btn((game.Length > 0 ? game : Ui.T("Эта игра", "This game")) + $" ({mine.Count})", onlyGame, () => Fill(root, true, days, query));
            Btn(Ui.T("Все скриншоты", "All screenshots") + $" ({all.Count})", !onlyGame, () => Fill(root, false, days, query));
            foreach (var (d, label) in new[] { (0, Ui.T("за всё время", "all time")), (7, Ui.T("7 дней", "7 days")), (30, Ui.T("30 дней", "30 days")) })
                Btn(label, days == d, () => Fill(root, onlyGame, d, query));
            root.Children.Add(top);
            var row = Ui.Row();
            var search = new TextBox { Text = query, Width = 220, Height = 28, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = Ui.T("Поиск по имени файла", "Search by file name") };
            search.KeyDown += (_, e) => { if (e.Key == Key.Enter) Fill(root, onlyGame, days, search.Text.Trim()); };
            row.Children.Add(search);
            row.Children.Add(Ui.Button(Ui.T("Найти", "Find"), () => Fill(root, onlyGame, days, search.Text.Trim()), height: 28));
            root.Children.Add(row);

            var shown = (onlyGame ? mine : all).Where(s => (days == 0 || s.Date >= DateTime.Today.AddDays(-days + 1))
                && (query.Length == 0 || Path.GetFileName(s.File).Contains(query, StringComparison.OrdinalIgnoreCase))).ToList();
            root.Children.Add(Ui.Text(Ui.T($"Найдено: {shown.Count}", $"Found: {shown.Count}") + (shown.Count > 60 ? Ui.T(" · показаны последние 60", " · showing the newest 60") : ""), 12.5, top: 6, bottom: 4));
            if (shown.Count == 0 && onlyGame)
                root.Children.Add(Ui.Text(Ui.T("Скриншотов этой игры пока нет — во «Всех скриншотах» есть остальные. Снимки Funky Скрин подписаны как «Funky», они тоже там.", "No screenshots of this game yet — the rest are in \"All screenshots\". Funky Screen pictures are named \"Funky\" and are there too."), 12.5));
            WrapPanel? grid = null;
            DateTime? lastDay = null;
            foreach (var s in shown.Take(60))
            {
                if (lastDay != s.Date.Date || grid == null)
                {
                    lastDay = s.Date.Date;
                    root.Children.Add(new TextBlock { Text = s.Date.ToString(Ui.T("dd.MM.yyyy", "dd MMM yyyy")), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6), Foreground = Ui.Muted });
                    grid = new WrapPanel();
                    root.Children.Add(grid);
                }
                grid.Children.Add(Tile(s));
            }
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static UIElement Tile(Shot s)
    {
        var img = new Image { Stretch = Stretch.UniformToFill };
        var pic = new Border { Width = 220, Height = 124, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = new SolidColorBrush(Color.FromRgb(0x24, 0x18, 0x2C)), Child = img, Cursor = Cursors.Hand, ToolTip = s.File };
        pic.MouseLeftButtonUp += (_, _) => { try { Process.Start(new ProcessStartInfo(s.File) { UseShellExecute = true }); } catch { } };
        Task.Run(() => Thumb(s.File)).ContinueWith(t => { if (t.Result != null) img.Source = t.Result; }, TaskScheduler.FromCurrentSynchronizationContext());
        var box = new StackPanel { Width = 220, Margin = new Thickness(0, 0, 12, 12) };
        box.Children.Add(pic);
        var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var folder = Ui.Button(Ui.T("Папка", "Folder"), () => Process.Start("explorer.exe", $"/select,\"{s.File}\""), height: 24);
        folder.FontSize = 11.5; folder.Padding = new Thickness(8, 0, 8, 0); folder.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(folder, Dock.Right);
        line.Children.Add(folder);
        line.Children.Add(new TextBlock { Text = $"{s.Game} · {s.Date:HH:mm}", FontSize = 11.5, Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        box.Children.Add(line);
        return box;
    }
}
