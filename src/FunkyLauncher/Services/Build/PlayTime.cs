// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №18 (free since 28.11, Funky) play time per modlist: counted from PLAY (game process start → exit), kept only on this PC.
/// The 28.11 layout: a line under PLAY on the modlist page and the "Play time" block (this week by day) under its Saves tab.
/// Not in the Nexus version.
/// </summary>
public static class PlayTime
{
    private static DateTime? _started;

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.GameStarted += (_, _) => _started = DateTime.Now;
        BuildTools.GameExited += Exited;
    }

    private static void Exited(ModlistInfo m, LaunchReport r)
    {
        var start = _started ?? DateTime.Now - r.RunTime;
        _started = null;
        if (r.Result == LaunchResult.NotStarted || r.RunTime < TimeSpan.FromMinutes(1)) return;
        var d = BuildData.Current;
        if (!d.Play.TryGetValue(m.Id, out var st)) d.Play[m.Id] = st = new PlayStats();
        st.Title = m.Title;
        st.Game = m.Game;
        st.Sessions.Add(new PlaySession { Start = start, Minutes = (int)Math.Round(r.RunTime.TotalMinutes), Crashed = r.Result == LaunchResult.Crashed });
        BuildData.Save();
        BuildTools.Log($"play time {m.Id}: {(int)r.RunTime.TotalMinutes} min");
        BuildTools.RefreshUi();
    }

    public static List<PlaySession> Sessions(string id) =>
        BuildData.Current.Play.TryGetValue(id, out var st) ? st.Sessions : new();

    private static TimeSpan Sum(IEnumerable<PlaySession> s, DateTime since, DateTime? until = null) =>
        TimeSpan.FromMinutes(s.Where(x => x.Start >= since && (until == null || x.Start < until)).Sum(x => x.Minutes));

    /// <summary>Total time played and the last start of a modlist (the plates on its page).</summary>
    public static (TimeSpan Played, DateTime? Last) Summary(string id)
    {
        var s = Sessions(id);
        return (Sum(s, DateTime.MinValue), s.Count == 0 ? null : s.Max(x => x.Start));
    }

    /// <summary>"42 h" / "35 min" for a plate.</summary>
    public static string Short(TimeSpan t) => t.TotalHours >= 1 ? Ui.T($"{(int)t.TotalHours} ч", $"{(int)t.TotalHours} h") : Ui.T($"{(int)t.TotalMinutes} мин", $"{(int)t.TotalMinutes} min");

    public static string Ago(DateTime d) => (DateTime.Today - d.Date).Days switch
    {
        0 => Ui.T("сегодня", "today"),
        1 => Ui.T("вчера", "yesterday"),
        _ => d.ToString("dd.MM.yyyy"),
    };

    /// <summary>The line under PLAY: played in total and the last start of the selected modlist.</summary>
    public static FrameworkElement LibraryLine()
    {
        var m = BuildTools.Selected;
        if (m == null || AppConfig.NexusEdition) return new Border();
        var s = Sessions(m.Id);
        if (s.Count == 0)
            return new TextBlock { Text = "◷ " + Ui.T("Время в игре начнёт считаться с ближайшего запуска", "Play time is counted from the next start"), FontSize = 12.5, Foreground = Ui.Muted, Margin = new Thickness(0, 4, 0, 0) };
        var last = s.MaxBy(x => x.Start)!;
        return new TextBlock
        {
            Text = "◷ " + Ui.T("Наиграно ", "Played ") + Ui.Hours(Sum(s, DateTime.MinValue)) + Ui.T(" · последний запуск ", " · last start ") + Ago(last.Start),
            FontSize = 12.5, Foreground = Ui.Cyan, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
        };
    }

    /// <summary>The "Play time" block: this week by day (Monday first) for the selected modlist.</summary>
    public static FrameworkElement WeekBlock()
    {
        var m = BuildTools.Selected;
        if (m == null || AppConfig.NexusEdition) return new Border();
        var s = Sessions(m.Id);
        var monday = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
        var days = Enumerable.Range(0, 7).Select(i => Sum(s, monday.AddDays(i), monday.AddDays(i + 1))).ToList();
        var week = TimeSpan.FromMinutes(days.Sum(x => x.TotalMinutes));
        var grid = new Grid { Margin = new Thickness(0, 24, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        left.Children.Add(Ui.Title(Ui.T("Время в игре", "Play time")));
        left.Children.Add(Ui.Text(Ui.T("За эту неделю", "This week"), 12.5));
        left.Children.Add(new TextBlock { Text = s.Count == 0 && week == TimeSpan.Zero ? "0" : Ui.Hours(week), FontSize = 32, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 0) });
        left.Children.Add(Ui.Text(Ui.T("Всего ", "Total ") + Ui.Hours(Sum(s, DateTime.MinValue)) + Ui.T($" · запусков {s.Count}", $" · starts {s.Count}"), 12, top: 4));
        grid.Children.Add(left);
        var bars = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Height = 120, VerticalAlignment = VerticalAlignment.Bottom };
        var max = Math.Max(1, days.Max(x => x.TotalMinutes));
        string[] ru = { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" }, en = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        for (var i = 0; i < 7; i++)
        {
            var col = new DockPanel { Margin = new Thickness(4, 0, 4, 0) };
            var label = new TextBlock { Text = Ui.T(ru[i], en[i]), FontSize = 11.5, Foreground = Ui.Muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(label, Dock.Bottom);
            col.Children.Add(label);
            var h = days[i].TotalMinutes <= 0 ? 4 : Math.Max(6, 90 * days[i].TotalMinutes / max);
            col.Children.Add(new Border { Height = h, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(6), Background = Ui.Pink, Opacity = days[i].TotalMinutes <= 0 ? 0.25 : 0.9, ToolTip = Ui.Hours(days[i]) });
            bars.Children.Add(col);
        }
        Grid.SetColumn(bars, 1);
        grid.Children.Add(bars);
        return grid;
    }
}

public sealed class PlayStats
{
    public string Title { get; set; } = "";
    public string Game { get; set; } = "";
    public List<PlaySession> Sessions { get; set; } = new();
}

public sealed class PlaySession
{
    public DateTime Start { get; set; }
    public int Minutes { get; set; }
    public bool Crashed { get; set; }
}
