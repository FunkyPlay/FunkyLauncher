// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>"Take the saves from the current modlist": on the install page of a build put in beside, and on the Saves tab.</summary>
public static class TakeSavesCard
{
    // what the last copy said, per modlist: it stays on the page until the launcher closes
    private static readonly Dictionary<string, (string Text, bool Bad)> Said = new();
    private static string _busy = "";

    /// <summary>Null when there is nothing to take and nothing to say.</summary>
    public static FrameworkElement? Make(Window owner, Settings s, Modlist m, Action refresh)
    {
        var offer = TakeSaves.For(s, m);
        var said = Said.TryGetValue(m.Id, out var t) ? t : default;
        if (offer == null && string.IsNullOrEmpty(said.Text)) return null;
        var p = new StackPanel();
        if (offer != null)
        {
            p.Children.Add(Line(Loc.F(offer.Kind == SeparateBuild.Current ? "saves.take.hint" : "saves.take.hint.other", offer.New.Count + offer.Newer, Name(offer.Kind)), "Text2"));
            var b = new Button
            {
                Content = _busy == m.Id ? Loc.T("saves.take.working") : offer.Kind == SeparateBuild.Current ? Loc.T("saves.take") : Loc.F("saves.take.other", Name(offer.Kind)),
                Style = (Style)Application.Current.FindResource("SecondaryButton"), FontSize = 12.5, MinHeight = 34, Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 9, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = _busy.Length == 0,
            };
            b.Click += async (_, _) => await RunAsync(owner, s, m, refresh);
            p.Children.Add(b);
        }
        if (!string.IsNullOrEmpty(said.Text))
        {
            var l = Line(said.Text, said.Bad ? "PcWarning" : "Ok");
            if (offer != null) l.Margin = new Thickness(0, 9, 0, 0);
            p.Children.Add(l);
        }
        return new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(13, 11, 13, 11), Background = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)), Child = p };
    }

    private static string Name(string kind) => Loc.T(kind == SeparateBuild.Funky ? "build.funky" : kind == SeparateBuild.Custom ? "build.custom" : "build.current");

    private static TextBlock Line(string text, string brush) => new() { Text = text, FontSize = 11.5, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.FindResource(brush) };

    internal static void Say(string id, string text, bool bad) => Said[id] = (text, bad);
    internal static void Forget(string id) => Said.Remove(id);

    /// <summary>What the player reads at the end.</summary>
    internal static (string Text, bool Bad) Outcome(TakeSaves.Result r) => r.Failed.Count == 0 ? (Loc.F("saves.take.done", r.Copied), false)
        : (Loc.F("saves.take.part", r.Copied, r.Copied + r.Failed.Count, string.Join(", ", r.Failed.Take(5)) + (r.Failed.Count > 5 ? "…" : ""), r.Reason), true);

    private static async Task RunAsync(Window owner, Settings s, Modlist m, Action refresh)
    {
        if (_busy.Length > 0 || TakeSaves.For(s, m) is not { } o) return;
        if (TakeSaves.Running(m)) { Say(m.Id, Loc.F("saves.take.fail", Loc.T("backup.err.running")), true); refresh(); return; }
        if (Dialog.Show(owner, Loc.F("saves.take.ask", o.New.Count + o.Same.Count, GtaInstallService.Gb(o.Bytes)), Loc.T("saves.take.title"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.Yes, Loc.T("saves.take.yes"), Loc.T("saves.take.no")) != MessageBoxResult.Yes) return;
        // "No" (also the window closed) keeps the player's: never replaced without his answer
        var replace = o.Same.Count > 0 && Dialog.Show(owner, Loc.F("saves.take.same", o.Same.Count, string.Join(", ", o.Same.Take(5)) + (o.Same.Count > 5 ? "…" : "")), Loc.T("saves.take.title"),
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Loc.T("saves.take.same.yes"), Loc.T("saves.take.same.no")) == MessageBoxResult.Yes;
        if (!replace && o.New.Count == 0) return; // he keeps the ones here: nothing to copy
        _busy = m.Id; Forget(m.Id); refresh();
        try { var r = await Task.Run(() => TakeSaves.Copy(s, m, o, replace)); var (text, bad) = Outcome(r); Say(m.Id, text, bad); }
        catch (Exception e) { AppLog.Write("take saves: " + e.Message); Say(m.Id, Loc.F("saves.take.fail", PlayerError.Reason(e)), true); }
        finally { _busy = ""; refresh(); }
    }
}
