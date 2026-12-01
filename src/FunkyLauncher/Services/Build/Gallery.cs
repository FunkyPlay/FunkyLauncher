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

            // style v5 (Design 01.12, Funky "да, берём"): two segments, the search and "Open folder" on one line
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Border Segment(params (string Text, bool On, Action Click)[] items)
            {
                var p = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var (text, on, click) in items)
                {
                    var b = new Button { Content = text, Height = 32, Padding = new Thickness(14, 0, 14, 0), FontSize = 13, Style = (Style)Application.Current.FindResource(on ? "SegmentActive" : "SegmentButton") };
                    b.Click += (_, _) => click();
                    p.Children.Add(b);
                }
                return new Border { Style = (Style)Application.Current.FindResource("SegmentHost"), Child = p, Margin = new Thickness(0, 0, 10, 6), VerticalAlignment = VerticalAlignment.Center };
            }
            var folder = Ui.Button(Ui.T("Открыть папку", "Open folder"), () =>
            {
                var dir = Roots().FirstOrDefault(d => (onlyGame ? mine : all).Any(s => s.File.StartsWith(d, StringComparison.OrdinalIgnoreCase))) ?? Roots().FirstOrDefault();
                if (dir != null) try { Process.Start("explorer.exe", $"\"{dir}\""); } catch { }
            }, height: 36);
            folder.Margin = new Thickness(10, 0, 0, 6);
            DockPanel.SetDock(folder, Dock.Right);
            top.Children.Add(folder);
            var search = new TextBox { Text = query, Width = 240, Height = 36, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = Ui.T("Поиск по дате или названию", "Search by date or name"), Margin = new Thickness(0, 0, 0, 6) };
            search.KeyDown += (_, e) => { if (e.Key == Key.Enter) Fill(root, onlyGame, days, search.Text.Trim()); };
            DockPanel.SetDock(search, Dock.Right);
            top.Children.Add(search);
            var segs = new WrapPanel();
            segs.Children.Add(Segment((Ui.T("Эта игра", "This game") + " · " + mine.Count, onlyGame, () => Fill(root, true, days, query)),
                                      (Ui.T("Все снимки", "All shots") + " · " + all.Count, !onlyGame, () => Fill(root, false, days, query))));
            segs.Children.Add(Segment((Ui.T("За всё время", "All time"), days == 0, () => Fill(root, onlyGame, 0, query)),
                                      (Ui.T("7 дней", "7 days"), days == 7, () => Fill(root, onlyGame, 7, query)),
                                      (Ui.T("30 дней", "30 days"), days == 30, () => Fill(root, onlyGame, 30, query))));
            top.Children.Add(segs);
            root.Children.Add(top);

            var shown = (onlyGame ? mine : all).Where(s => (days == 0 || s.Date >= DateTime.Today.AddDays(-days + 1))
                && (query.Length == 0 || Path.GetFileName(s.File).Contains(query, StringComparison.OrdinalIgnoreCase) || s.Date.ToString("dd.MM.yyyy").Contains(query))).ToList();
            root.Children.Add(Ui.Text(Ui.T($"Найдено: {shown.Count}", $"Found: {shown.Count}") + (shown.Count > 60 ? Ui.T(" · показаны последние 60", " · showing the newest 60") : ""), 12.5, top: 6, bottom: 4));
            if (shown.Count == 0 && onlyGame)
                root.Children.Add(Ui.Text(Ui.T("Скриншотов этой игры пока нет — во «Всех скриншотах» есть остальные. Снимки Funky Скрин подписаны как «Funky», они тоже там.", "No screenshots of this game yet — the rest are in \"All screenshots\". Funky Screen pictures are named \"Funky\" and are there too."), 12.5));
            System.Windows.Controls.Primitives.UniformGrid? grid = null;
            DateTime? lastDay = null;
            foreach (var s in shown.Take(60))
            {
                if (lastDay != s.Date.Date || grid == null)
                {
                    lastDay = s.Date.Date;
                    root.Children.Add(new TextBlock { Text = s.Date.ToString(Ui.T("d MMMM", "d MMMM"), System.Globalization.CultureInfo.GetCultureInfo(Ui.T("ru-RU", "en-US"))), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 8), Foreground = Ui.Muted });
                    grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, HorizontalAlignment = HorizontalAlignment.Stretch };
                    root.Children.Add(grid);
                }
                grid.Children.Add(Tile(s));
            }
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static UIElement Tile(Shot s)
    {
        var img = new Image { Stretch = Stretch.UniformToFill };
        // style v5: a 16:9 picture, radius 16, the time as a plate on it; "Folder" under it
        var shotGrid = new Grid();
        shotGrid.Children.Add(img);
        shotGrid.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 2, 7, 2),
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0x0A, 0x0A, 0x10)), Child = new TextBlock { Text = s.Date.ToString("HH:mm"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White } });
        var pic = new Border { Height = 150, CornerRadius = new CornerRadius(16), ClipToBounds = true, Background = new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1B)), Child = shotGrid, Cursor = Cursors.Hand, ToolTip = s.File };
        pic.MouseLeftButtonUp += (_, _) => { try { Process.Start(new ProcessStartInfo(s.File) { UseShellExecute = true }); } catch { } };
        Task.Run(() => Thumb(s.File)).ContinueWith(t => { if (t.Result != null) img.Source = t.Result; }, TaskScheduler.FromCurrentSynchronizationContext());
        var box = new StackPanel { Margin = new Thickness(0, 0, 14, 14) };
        box.Children.Add(pic);
        var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var folder = Ui.Button(Ui.T("Папка", "Folder"), () => Process.Start("explorer.exe", $"/select,\"{s.File}\""), height: 24);
        folder.FontSize = 11.5; folder.Padding = new Thickness(8, 0, 8, 0); folder.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(folder, Dock.Right);
        line.Children.Add(folder);
        line.Children.Add(new TextBlock { Text = s.Game, FontSize = 11.5, Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        box.Children.Add(line);
        return box;
    }
}
